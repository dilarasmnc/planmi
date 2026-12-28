using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Clinics;
using PlanMi.Application.Common;
using PlanMi.Application.Consent;
using PlanMi.Domain.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;
using PlanMi.Infrastructure.Persistence;

namespace PlanMi.Infrastructure.Demo;

public sealed record DemoSeedResult(Guid ClinicId, int Appointments, int Patients, bool Replaced);

/// <summary>
/// Demo kliniği (<c>dotnet run --project backend/src/PlanMi.Api -- seed-demo</c>). Development'ta veya açık izinle (<c>Demo__AllowSeed=true</c>
/// + <c>Demo__Password</c>, <see cref="DemoSeedPolicy"/>); aksi halde <see cref="InvalidOperationException"/> fırlatır ve hiçbir şeye dokunmaz. Tekrar çalıştırılınca slug'ı <c>demo</c> olan kliniği tüm
/// verisiyle siler ve bugüne göre yeniden kurar (son 3 hafta + gelecek 3 hafta randevu).
/// Veri doğrudan yazılır (servis katmanı geçmişe randevu yazmaya izin vermez); çift randevu olmaması seeder'ın kendi doluluk
/// takibiyle sağlanır ve entegrasyon testiyle denetlenir. Rastgelelik sabit tohumludur: aynı gün aynı veri.
/// </summary>
public sealed class DemoSeeder(AppDbContext db, IHostEnvironment env, IConfiguration config, IPasswordHasher<User> hasher, IFileStorage storage,
    IClock clock, ILogger<DemoSeeder> log)
{
    private static readonly TimeOnly WorkStart = new(9, 0), WorkEnd = new(18, 0), BreakStart = new(12, 30), BreakEnd = new(13, 30);
    private static readonly TimeOnly SaturdayEnd = new(14, 0);
    private string password = DemoContent.DevPassword;

    public async Task<DemoSeedResult> RunAsync(CancellationToken ct = default)
    {
        password = DemoSeedPolicy.ResolvePassword(env.IsDevelopment(), config.GetValue("Demo:AllowSeed", false), config["Demo:Password"]);

        db.DisableTenantGuard();
        var replaced = await ResetAsync(DemoContent.Slug, ct);
        var result = await BuildAsync(ct);
        log.LogInformation("Demo clinic seeded: {Appointments} appointments, {Patients} patients.", result.Appointments, result.Patients);
        return result with { Replaced = replaced };
    }

    // ------------------------------------------------------------------ Sıfırlama

    /// <summary>
    /// Kliniği ve ona bağlı tüm satırları bağımlılık sırasıyla siler. Klinik verisi içeren her tablo burada olmalıdır;
    /// <see cref="ResetCoveredTypes"/> ile model karşılaştırılır (entegrasyon testi), yeni tablo unutulursa test kırılır.
    /// </summary>
    public async Task<bool> ResetAsync(string slug, CancellationToken ct)
    {
        var clinic = await db.Clinics.AsNoTracking().FirstOrDefaultAsync(c => c.Slug == slug, ct);
        if (clinic is null) return false;
        var id = clinic.Id;

        // Depodaki dosyalar (logo, kapak, galeri).
        var page = await db.ClinicPages.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(p => p.ClinicId == id, ct);
        var paths = await db.GalleryImages.IgnoreQueryFilters().Where(g => g.ClinicId == id).Select(g => g.StoragePath).ToListAsync(ct);
        if (page?.LogoPath is { } lp) paths.Add(lp);
        if (page?.CoverPath is { } cp) paths.Add(cp);
        foreach (var p in paths)
            try { await storage.DeleteAsync(p, ct); } catch (Exception e) { log.LogWarning("Demo file could not be deleted: {Error}", e.GetType().Name); }

        var dentists = db.Dentists.IgnoreQueryFilters().Where(d => d.ClinicId == id).Select(d => d.Id);
        var treatments = db.TreatmentTypes.IgnoreQueryFilters().Where(t => t.ClinicId == id).Select(t => t.Id);
        var users = db.Users.Where(u => u.ClinicId == id).Select(u => u.Id);

        // Yeniden deneme stratejisi açık olduğundan işlem stratejinin içinde yürür (tümü ya da hiçbiri).
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.AiContentDrafts.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.Notifications.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.SatisfactionSurveys.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.DataSubjectRequests.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.Faqs.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.GalleryImages.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.ClinicSocialLinks.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.ClinicPageSections.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.ClinicPages.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.AppointmentAccessTokens.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.EmailVerificationCodes.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.ConsentRecords.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.AppointmentNotes.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.AppointmentStatusHistory.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.TreatmentSeriesSessions.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.Appointments.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.TreatmentSeries.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.Patients.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.ConsentTexts.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.ReservedBlocks.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.TimeOffs.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.WorkingHours.Where(x => dentists.Contains(x.DentistId)).ExecuteDeleteAsync(ct);
        await db.BreakTimes.Where(x => dentists.Contains(x.DentistId)).ExecuteDeleteAsync(ct);
        await db.DentistTreatmentTypes.Where(x => dentists.Contains(x.DentistId)).ExecuteDeleteAsync(ct);
        await db.TreatmentTypeUnits.Where(x => treatments.Contains(x.TreatmentTypeId)).ExecuteDeleteAsync(ct);
        await db.Dentists.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.Units.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.TreatmentTypes.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.ClinicOpeningHours.IgnoreQueryFilters().Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.RefreshTokens.Where(x => users.Contains(x.UserId)).ExecuteDeleteAsync(ct);
        await db.PasswordResetTokens.Where(x => users.Contains(x.UserId)).ExecuteDeleteAsync(ct);
        await db.AuditLogs.Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.Users.Where(x => x.ClinicId == id).ExecuteDeleteAsync(ct);
        await db.Clinics.Where(x => x.Id == id).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);
        });
        return true;
    }

    /// <summary><see cref="ResetAsync"/>'in sildiği tablolar (test, modeldeki klinik tablolarıyla karşılaştırır).</summary>
    public static readonly Type[] ResetCoveredTypes =
    [
        typeof(AiContentDraft), typeof(Faq), typeof(GalleryImage), typeof(ClinicSocialLink), typeof(ClinicPageSection), typeof(ClinicPage),
        typeof(AppointmentAccessToken), typeof(EmailVerificationCode), typeof(ConsentRecord), typeof(AppointmentNote),
        typeof(AppointmentStatusHistory), typeof(TreatmentSeriesSession), typeof(Appointment), typeof(TreatmentSeries), typeof(Patient),
        typeof(ConsentText), typeof(ReservedBlock), typeof(TimeOff), typeof(WorkingHour), typeof(BreakTime), typeof(DentistTreatmentType),
        typeof(TreatmentTypeUnit), typeof(Dentist), typeof(Unit), typeof(TreatmentType), typeof(ClinicOpeningHour), typeof(RefreshToken),
        typeof(PasswordResetToken), typeof(AuditLog), typeof(User), typeof(Clinic), typeof(Notification), typeof(SatisfactionSurvey), typeof(DataSubjectRequest),
        typeof(EmailDailyUsage), // platform sayacı: klinik verisi değil, silinmez
        typeof(JobRun), // platform iş kaydı: klinik verisi değil, silinmez
    ];

    // ------------------------------------------------------------------ Kurulum

    private async Task<DemoSeedResult> BuildAsync(CancellationToken ct)
    {
        var now = clock.UtcNow;
        var rnd = new Random(2026);
        var clinic = new Clinic
        {
            Name = DemoContent.ClinicName, Slug = DemoContent.Slug,
            Phone = "0216 555 01 23", Email = "iletisim@papatya-dis.example",
            Address = "Papatya Sokak No: 7", City = "İstanbul", District = "Kadıköy",
            Latitude = 40.9878, Longitude = 29.0290,
            OnlineBookingAutoConfirm = true, CreatedAtUtc = now.AddDays(-60),
        };
        db.Clinics.Add(clinic);
        var tz = TimeZoneInfo.FindSystemTimeZoneById(clinic.TimeZoneId);
        DateTime Utc(DateOnly d, TimeOnly t) => TimeZoneInfo.ConvertTimeToUtc(d.ToDateTime(t), tz);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, tz));

        // Kullanıcılar
        User NewUser(string name, string email, UserRole role)
        {
            var u = new User { ClinicId = clinic.Id, FullName = name, Email = email, NormalizedEmail = Security.NormalizeEmail(email), Role = role };
            u.PasswordHash = hasher.HashPassword(u, password);
            db.Users.Add(u);
            return u;
        }
        var admin = NewUser("Ayşe Yılmaz", DemoContent.AdminEmail, UserRole.ClinicAdmin);
        var dentistUser = NewUser("Elif Kaya", DemoContent.DentistEmail, UserRole.Dentist);
        var receptionist = NewUser("Can Demir", DemoContent.ReceptionistEmail, UserRole.Receptionist);

        // Tedaviler, üniteler, açılış saatleri, KVKK metinleri
        var treatments = ClinicDefaults.TreatmentTypes(clinic.Id).ToList();
        foreach (var t in treatments)
            if (DemoContent.Treatments.TryGetValue(t.Name.Tr!, out var info)) { t.Description = Copy(info.Description); t.Price = info.Price; }
        db.TreatmentTypes.AddRange(treatments);
        TreatmentType Tr(string name) => treatments.Single(t => t.Name.Tr == name);
        var units = new[] { new Unit { ClinicId = clinic.Id, Name = "Ünite 1", DisplayOrder = 0 }, new Unit { ClinicId = clinic.Id, Name = "Ünite 2", DisplayOrder = 1 } };
        db.Units.AddRange(units);
        db.ClinicOpeningHours.AddRange(ClinicDefaults.OpeningHours(clinic.Id));
        var texts = ConsentTextService.DefaultsFor(clinic.Id).ToList();
        foreach (var t in texts) t.CreatedAtUtc = clinic.CreatedAtUtc;
        db.ConsentTexts.AddRange(texts);
        var notice = texts.Single(t => t.Kind == ConsentTextKind.InformationNotice);
        var explicitText = texts.Single(t => t.Kind == ConsentTextKind.ExplicitConsent);

        // Hekimler + çalışma planı
        var dentists = new List<(Dentist Entity, DemoContent.DemoDentist Info)>();
        for (var i = 0; i < DemoContent.Dentists.Length; i++)
        {
            var info = DemoContent.Dentists[i];
            var d = new Dentist
            {
                ClinicId = clinic.Id, FullName = info.FullName, Title = info.Title, Specialty = Copy(info.Specialty),
                Education = Copy(info.Education), Bio = Copy(info.Bio), ExperienceYears = info.ExperienceYears, DisplayOrder = i,
                UserId = i == 0 ? dentistUser.Id : null,
            };
            foreach (var name in info.Treatments) d.TreatmentTypes.Add(new DentistTreatmentType { DentistId = d.Id, TreatmentTypeId = Tr(name).Id });
            foreach (var day in info.Days)
            {
                var end = day == DayOfWeek.Saturday ? SaturdayEnd : WorkEnd;
                d.WorkingHours.Add(new WorkingHour { DentistId = d.Id, DayOfWeek = day, Start = WorkStart, End = end });
                if (day != DayOfWeek.Saturday) d.Breaks.Add(new BreakTime { DentistId = d.Id, DayOfWeek = day, Start = BreakStart, End = BreakEnd });
            }
            db.Dentists.Add(d);
            dentists.Add((d, info));
        }
        var elif = dentists[0].Entity;
        var mehmet = dentists[1].Entity;

        // Doluluk takibi (hekim ve ünite başına), çift randevu olmaması için.
        var busy = new Dictionary<Guid, List<(DateTime S, DateTime E)>>();
        bool Free(Guid key, DateTime s, DateTime e) => !busy.TryGetValue(key, out var l) || l.All(x => x.E <= s || x.S >= e);
        void Take(Guid key, DateTime s, DateTime e) { if (!busy.TryGetValue(key, out var l)) busy[key] = l = []; l.Add((s, e)); }

        // İzin günü: Mehmet Bey, gelecek haftanın çarşambası.
        var leaveDay = today.AddDays(7);
        while (leaveDay.DayOfWeek != DayOfWeek.Wednesday) leaveDay = leaveDay.AddDays(1);
        db.TimeOffs.Add(new TimeOff
        {
            ClinicId = clinic.Id, DentistId = mehmet.Id, StartUtc = Utc(leaveDay, TimeOnly.MinValue), EndUtc = Utc(leaveDay.AddDays(1), TimeOnly.MinValue),
            Type = TimeOffType.Leave, Reason = "Kongre",
        });
        Take(mehmet.Id, Utc(leaveDay, TimeOnly.MinValue), Utc(leaveDay.AddDays(1), TimeOnly.MinValue));

        // Acil blokları: Elif Hanım, önümüzdeki iki hafta her iş günü 17:00–17:30.
        for (var d = today; d < today.AddDays(14); d = d.AddDays(1))
        {
            if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            var (s, e) = (Utc(d, new(17, 0)), Utc(d, new(17, 30)));
            db.ReservedBlocks.Add(new ReservedBlock { ClinicId = clinic.Id, DentistId = elif.Id, StartUtc = s, EndUtc = e, Note = "Acil hasta için ayrıldı" });
            Take(elif.Id, s, e);
        }

        // Hastalar
        var patients = DemoContent.Patients.Select((p, i) =>
        {
            var email = $"{Ascii(p.Name).Replace(' ', '.')}@example.com";
            return new Patient
            {
                ClinicId = clinic.Id, FullName = p.Name, Phone = $"0555 000 {i / 10 % 10}{i % 10} {10 + i:00}",
                Email = email, NormalizedEmail = Security.NormalizeEmail(email),
                PreferredLanguage = p.English ? Language.En : Language.Tr, CreatedAtUtc = now.AddDays(-50 + i),
            };
        }).ToList();
        db.Patients.AddRange(patients);

        var appointments = new List<Appointment>();
        Appointment Book(Patient p, Dentist d, Unit u, TreatmentType t, DateTime start, AppointmentStatus status, AppointmentSource source,
            string? complaint = null)
        {
            var end = start.AddMinutes(t.DurationMinutes);
            var created = Min(now, start.AddDays(-rnd.Next(1, 15))).AddMinutes(-rnd.Next(0, 600));
            var a = new Appointment
            {
                ClinicId = clinic.Id, PatientId = p.Id, DentistId = d.Id, UnitId = u.Id, TreatmentTypeId = t.Id, StartUtc = start, EndUtc = end,
                Status = status, Source = source, ComplaintText = complaint, CreatedAtUtc = created,
                CreatedByUserId = source == AppointmentSource.Online ? null : receptionist.Id,
            };
            var initial = status == AppointmentStatus.Pending ? AppointmentStatus.Pending : AppointmentStatus.Confirmed;
            a.History.Add(new AppointmentStatusHistory
            {
                ClinicId = clinic.Id, AppointmentId = a.Id, Change = AppointmentChange.Created, ToStatus = initial, CreatedAtUtc = created,
                ChangedByUserId = a.CreatedByUserId,
            });
            if (status != initial)
            {
                var at = status == AppointmentStatus.Cancelled ? Min(now, created.AddHours(rnd.Next(2, 48))) : end.AddMinutes(10);
                if (status == AppointmentStatus.Cancelled)
                {
                    a.CancelledAtUtc = at;
                    a.CancelReason = DemoContent.CancelReasons[rnd.Next(DemoContent.CancelReasons.Length)];
                }
                a.UpdatedAtUtc = at;
                a.History.Add(new AppointmentStatusHistory
                {
                    ClinicId = clinic.Id, AppointmentId = a.Id, Change = AppointmentChange.StatusChanged, FromStatus = initial, ToStatus = status,
                    CreatedAtUtc = at, ChangedByUserId = status == AppointmentStatus.Cancelled && source == AppointmentSource.Online ? null
                        : d.Id == elif.Id ? dentistUser.Id : receptionist.Id,
                });
            }
            if (status == AppointmentStatus.Completed && rnd.Next(4) == 0)
                a.Notes.Add(new AppointmentNote
                {
                    ClinicId = clinic.Id, AppointmentId = a.Id, AuthorUserId = d.Id == elif.Id ? dentistUser.Id : receptionist.Id,
                    Body = DemoContent.Notes[rnd.Next(DemoContent.Notes.Length)], CreatedAtUtc = end.AddMinutes(5),
                });
            // KVKK: aydınlatma (zorunlu), açık rıza (şikâyet varsa verilmiş), AI aktarımı (verilmedi).
            var online = source == AppointmentSource.Online;
            var hasConsent = complaint is not null;
            foreach (var (kind, granted, text) in new[]
            {
                (ConsentKind.InformationNoticeAcknowledged, true, notice), (ConsentKind.ExplicitConsent, hasConsent, explicitText),
                (ConsentKind.AiTransfer, false, explicitText),
            })
                db.ConsentRecords.Add(new ConsentRecord
                {
                    ClinicId = clinic.Id, PatientId = p.Id, AppointmentId = a.Id, Channel = online ? ConsentChannel.Online : ConsentChannel.Staff,
                    RecordedByUserId = online ? null : receptionist.Id, Kind = kind, Granted = granted, ConsentTextId = text.Id, CreatedAtUtc = created,
                });
            if (status is not AppointmentStatus.Cancelled)
            {
                Take(d.Id, start, end);
                Take(u.Id, start, end);
                Take(p.Id, start, end);
            }
            appointments.Add(a);
            db.Appointments.Add(a);
            return a;
        }

        DateOnly NextWorkday(DateOnly d, Dentist who)
        {
            var days = dentists.Single(x => x.Entity == who).Info.Days;
            while (!days.Contains(d.DayOfWeek) || d == leaveDay) d = d.AddDays(1);
            return d;
        }

        // Çok seanslı seri: kanal tedavisi, 3 seans, 7 gün arayla (1. seans geçmişte tamamlandı, 2. seans randevulu, 3. planlı).
        var canal = Tr("Kanal tedavisi");
        var seriesPatient = patients.Single(p => p.FullName == "Selin Aydın");
        var series = new TreatmentSeries
        {
            ClinicId = clinic.Id, PatientId = seriesPatient.Id, TreatmentTypeId = canal.Id, DentistId = elif.Id, IntervalDays = 7,
            CreatedByUserId = dentistUser.Id, CreatedAtUtc = now.AddDays(-12),
        };
        var s1 = NextWorkday(today.AddDays(-8), elif);
        var s2 = NextWorkday(today.AddDays(2), elif);
        var s3 = NextWorkday(s2.AddDays(7), elif);
        var a1 = Book(seriesPatient, elif, units[0], canal, Utc(s1, new(10, 0)), AppointmentStatus.Completed, AppointmentSource.Staff);
        var a2 = Book(seriesPatient, elif, units[0], canal, Utc(s2, new(10, 0)), AppointmentStatus.Confirmed, AppointmentSource.Staff);
        series.Sessions.Add(new TreatmentSeriesSession { ClinicId = clinic.Id, SeriesId = series.Id, SessionNo = 1, PlannedDate = s1, AppointmentId = a1.Id });
        series.Sessions.Add(new TreatmentSeriesSession { ClinicId = clinic.Id, SeriesId = series.Id, SessionNo = 2, PlannedDate = s2, AppointmentId = a2.Id });
        series.Sessions.Add(new TreatmentSeriesSession { ClinicId = clinic.Id, SeriesId = series.Id, SessionNo = 3, PlannedDate = s3 });
        db.TreatmentSeries.Add(series);

        // Diğer randevular: son 3 hafta + gelecek 3 hafta, gün başına hekim doluluğu ~%55 (geçmiş) / ~%40 (gelecek, uzaklaştıkça azalır).
        var others = patients.Where(p => p != seriesPatient).ToList();
        for (var day = today.AddDays(-21); day <= today.AddDays(21); day = day.AddDays(1))
        {
            foreach (var (d, info) in dentists)
            {
                if (!info.Days.Contains(day.DayOfWeek)) continue;
                var options = info.Treatments.Select(Tr).Where(t => !t.IsEmergencyType && !t.IsMultiSession).ToList();
                var past = day < today;
                var fill = past ? 0.55 : Math.Max(0.15, 0.5 - (day.DayNumber - today.DayNumber) * 0.015);
                var end = day.DayOfWeek == DayOfWeek.Saturday ? SaturdayEnd : WorkEnd;
                for (var t = WorkStart; t < end;)
                {
                    var treatment = options[rnd.Next(options.Count)];
                    var tEnd = t.AddMinutes(treatment.DurationMinutes);
                    var overBreak = day.DayOfWeek != DayOfWeek.Saturday && t < BreakEnd && tEnd > BreakStart;
                    if (tEnd > end || tEnd < t) break;
                    if (overBreak) { t = BreakEnd; continue; }
                    var (s, e) = (Utc(day, t), Utc(day, tEnd));
                    var unit = units.FirstOrDefault(u => Free(u.Id, s, e));
                    if (rnd.NextDouble() < fill && unit is not null && Free(d.Id, s, e))
                    {
                        var online = rnd.NextDouble() < 0.35;
                        var status = e <= now
                            ? Pick(rnd, (0.80, AppointmentStatus.Completed), (0.08, AppointmentStatus.NoShow), (0.12, AppointmentStatus.Cancelled))
                            : s <= now ? AppointmentStatus.Confirmed
                            : Pick(rnd, (0.08, online ? AppointmentStatus.Pending : AppointmentStatus.Confirmed), (0.10, AppointmentStatus.Cancelled),
                                (0.82, AppointmentStatus.Confirmed));
                        var complaint = online && rnd.Next(3) == 0 ? DemoContent.Complaints[rnd.Next(DemoContent.Complaints.Length)] : null;
                        var patient = others[rnd.Next(others.Count)];
                        for (var tries = 0; tries < 5 && !Free(patient.Id, s, e); tries++) patient = others[rnd.Next(others.Count)];
                        if (!Free(patient.Id, s, e)) { t = t.AddMinutes(30); continue; }
                        Book(patient, d, unit, treatment, s,
                            status, online ? AppointmentSource.Online : rnd.Next(3) == 0 ? AppointmentSource.Phone : AppointmentSource.Staff, complaint);
                        t = tEnd.AddMinutes(rnd.Next(3) == 0 ? 15 : 0);
                    }
                    else t = t.AddMinutes(30);
                }
            }
        }

        // İç memnuniyet anketi (4.2): geçmiş "Geldi" randevularının çoğuna anket gitmiş, bir kısmı yanıtlanmış
        // (raporlardaki anket kartı demoda dolu görünsün). Yalnızca panelde görünür.
        foreach (var a in appointments.Where(a => a.Status == AppointmentStatus.Completed && a.EndUtc.AddHours(3) <= now).ToList())
        {
            if (rnd.NextDouble() > 0.7) continue;
            var p = patients.Single(x => x.Id == a.PatientId);
            var sentAt = a.EndUtc.AddHours(3);
            db.Notifications.Add(new Notification
            {
                ClinicId = clinic.Id, Kind = NotificationKind.SatisfactionSurvey, Channel = NotificationChannel.Email, DedupKey = $"survey:{a.Id:N}",
                AppointmentId = a.Id, PatientId = p.Id, AppointmentStartUtc = a.StartUtc, Recipient = p.Email!, Language = p.PreferredLanguage,
                DueAtUtc = sentAt, Status = NotificationStatus.Sent, Attempts = 1, SentAtUtc = sentAt, CreatedAtUtc = a.EndUtc,
            });
            if (rnd.NextDouble() > 0.55) continue;
            var score = Pick(rnd, (0.55, 5), (0.25, 4), (0.10, 3), (0.06, 2), (0.04, 1));
            var options = DemoContent.SurveyComments.Where(c => score >= 4 ? c.MinScore >= 3 : score == 3 ? c.MinScore <= 3 : c.MinScore == 1).ToArray();
            var comment = rnd.Next(3) == 0 ? options[rnd.Next(options.Length)] : default;
            db.SatisfactionSurveys.Add(new SatisfactionSurvey
            {
                ClinicId = clinic.Id, AppointmentId = a.Id, PatientId = p.Id, DentistId = a.DentistId, Score = score,
                Comment = comment.Tr is null ? null : p.PreferredLanguage == Language.En ? comment.En : comment.Tr,
                CreatedAtUtc = Min(now, sentAt.AddHours(rnd.Next(1, 30))),
            });
        }

        // Tanıtım sayfası (yayında), bölümler, SSS, görseller
        var page = new ClinicPage
        {
            ClinicId = clinic.Id, IsPublished = true, PublishedAtUtc = now.AddDays(-30), UpdatedAtUtc = now.AddDays(-2),
            Tagline = Copy(DemoContent.Tagline), About = Copy(DemoContent.About), SeoTitle = Copy(DemoContent.SeoTitle),
            SeoDescription = Copy(DemoContent.SeoDescription), ShowMap = true,
        };
        (page.LogoUrl, page.LogoPath) = await SaveAssetAsync(clinic.Id, "logo.png", ct);
        (page.CoverUrl, page.CoverPath) = await SaveAssetAsync(clinic.Id, "cover.jpg", ct);
        db.ClinicPages.Add(page);
        var sections = new[] { PageSectionKey.About, PageSectionKey.Treatments, PageSectionKey.Dentists, PageSectionKey.Gallery,
            PageSectionKey.Faq, PageSectionKey.OpeningHours, PageSectionKey.Contact };
        for (var i = 0; i < sections.Length; i++) db.ClinicPageSections.Add(new ClinicPageSection { ClinicId = clinic.Id, Key = sections[i], DisplayOrder = i });
        for (var i = 0; i < DemoContent.Faqs.Length; i++)
            db.Faqs.Add(new Faq { ClinicId = clinic.Id, Question = Copy(DemoContent.Faqs[i].Question), Answer = Copy(DemoContent.Faqs[i].Answer), DisplayOrder = i });
        var captions = new[]
        {
            DemoContent.L("Bekleme alanı (temsili görsel)", "Waiting area (illustrative image)"),
            DemoContent.L("Tedavi ünitesi (temsili görsel)", "Treatment unit (illustrative image)"),
            DemoContent.L("Klinik girişi (temsili görsel)", "Clinic entrance (illustrative image)"),
        };
        for (var i = 0; i < 3; i++)
        {
            var (url, path) = await SaveAssetAsync(clinic.Id, $"gallery-{i + 1}.jpg", ct);
            db.GalleryImages.Add(new GalleryImage { ClinicId = clinic.Id, Url = url, StoragePath = path, Caption = captions[i], DisplayOrder = i });
        }

        db.AuditLogs.Add(new AuditLog
        {
            ClinicId = clinic.Id, Action = "demo.seed", EntityType = nameof(Clinic), EntityId = clinic.Id.ToString(),
            Details = System.Text.Json.JsonSerializer.Serialize(new { appointments = appointments.Count, patients = patients.Count }),
        });
        await db.SaveChangesAsync(ct);
        return new DemoSeedResult(clinic.Id, appointments.Count, patients.Count, false);
    }

    private async Task<(string Url, string Path)> SaveAssetAsync(Guid clinicId, string name, CancellationToken ct)
    {
        await using var s = typeof(DemoSeeder).Assembly.GetManifestResourceStream($"PlanMi.Demo.{name}")
            ?? throw new InvalidOperationException($"Demo asset missing: {name}");
        var ext = Path.GetExtension(name);
        var path = $"clinics/{clinicId}/page/demo-{Path.GetFileNameWithoutExtension(name)}-{Guid.NewGuid():N}{ext}";
        var url = await storage.SaveAsync(path, s, ext == ".png" ? "image/png" : "image/jpeg", ct);
        return (url, path);
    }

    private static LocalizedText Copy(LocalizedText t) => new() { Tr = t.Tr, En = t.En };
    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;

    private static T Pick<T>(Random rnd, params (double Weight, T Value)[] items)
    {
        var x = rnd.NextDouble() * items.Sum(i => i.Weight);
        foreach (var (w, v) in items) { if ((x -= w) < 0) return v; }
        return items[^1].Value;
    }

    /// <summary>"Şule Altın" → "sule altin" (demo e-posta adresleri için).</summary>
    private static string Ascii(string s) => new(s.ToLowerInvariant().Select(c => c switch
    {
        'ç' => 'c', 'ğ' => 'g', 'ı' => 'i', 'i' => 'i', 'ö' => 'o', 'ş' => 's', 'ü' => 'u', 'İ' => 'i', _ => c,
    }).ToArray());
}
