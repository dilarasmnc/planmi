using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Clinics;
using PlanMi.Application.Common;
using PlanMi.Application.Scheduling;
using PlanMi.Domain.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Appointments;

public sealed record PatientInput(string FullName, string? Phone, string? Email, Language? Language);
public sealed record PatientDto(Guid Id, string FullName, string? Phone, string? Email, Language PreferredLanguage);

/// <summary>
/// Personelin randevu girişi. Zamanlar offset'li ISO 8601 (ör. 2027-01-05T09:00:00+03:00).
/// <c>AllowOutsideWorkingHours</c>: "mesai dışı, yine de kaydet" onayı; çift randevuyu hiçbir zaman açmaz.
/// <c>UnitId</c> boşsa uygun ilk ünite atanır.
/// KVKK (online akışla aynı kurallar): <c>InformationNoticeConfirmed</c> "Hastaya aydınlatma metni bildirildi" — zorunlu
/// (bilgilendirmedir, rıza değil). <c>ExplicitConsent</c> "Hasta açık rıza verdi" — isteğe bağlı; şikâyet yalnızca açık rızayla girilir.
/// <c>CheckupReminderConsent</c>: hasta kontrol hatırlatması istedi (isteğe bağlı; işaretlenince ayrı onay satırı, 4.1).
/// </summary>
public sealed record CreateAppointmentRequest(
    Guid? PatientId, PatientInput? Patient, Guid TreatmentTypeId, Guid DentistId, Guid? UnitId,
    DateTimeOffset Start, int? DurationMinutes, bool IsEmergency, bool AllowOutsideWorkingHours,
    AppointmentSource? Source, string? ComplaintText, string? Note, bool InformationNoticeConfirmed, Guid? SeriesSessionId = null,
    bool ExplicitConsent = false, bool CheckupReminderConsent = false);

public sealed record UpdateAppointmentRequest(
    Guid Version, Guid TreatmentTypeId, Guid DentistId, Guid? UnitId, DateTimeOffset Start, int? DurationMinutes,
    bool IsEmergency, bool AllowOutsideWorkingHours, string? ComplaintText);

/// <summary>Takvimde sürükle-bırak: süre korunur; hekim/ünite verilmezse aynısı kalır.</summary>
public sealed record MoveAppointmentRequest(Guid Version, DateTimeOffset Start, Guid? DentistId, Guid? UnitId, bool AllowOutsideWorkingHours);

public sealed record ChangeStatusRequest(Guid Version, AppointmentStatus Status, string? Reason);
public sealed record AddNoteRequest(string Body);

public sealed record AppointmentListItem(
    Guid Id, Guid PatientId, string PatientName, string? PatientPhone, Guid DentistId, Guid UnitId,
    Guid TreatmentTypeId, LocalizedText TreatmentName, DateTime StartUtc, DateTime EndUtc,
    AppointmentStatus Status, AppointmentSource Source, bool IsEmergency, bool IsOutsideWorkingHours, Guid Version,
    Guid? SeriesId, int? SessionNo, int? SessionCount);

/// <summary>Onay bekleyenler: <c>Total</c> tümünün sayısı, <c>Items</c> en yakın tarihli ilk 100.</summary>
public sealed record PendingAppointmentsDto(int Total, IReadOnlyList<AppointmentListItem> Items);

/// <summary>
/// Özet sayfası: klinik saat dilimindeki bugün. <c>PendingCount</c> = başlangıcı gelmemiş "onay bekliyor" randevular;
/// <c>WeekCancelledCount</c> = bu hafta (pazartesi–pazar) için planlanmışken iptal edilen randevular.
/// Hekim yalnızca kendi randevularını görür (sayılar dahil).
/// <c>StalePending</c> (yalnızca yönetici): 24 saatten uzun süredir onay bekleyen, başlangıcı gelmemiş randevular (en eski önce, en fazla
/// 20; <c>StalePendingCount</c> toplam). Hatırlatma yalnızca onaylı randevulara gittiği için yönetici uyarılır (4.1).
/// </summary>
public sealed record DashboardDto(DateOnly Today, int TodayCount, int PendingCount, int WeekCancelledCount,
    IReadOnlyList<AppointmentListItem> TodayAppointments, int StalePendingCount, IReadOnlyList<StalePendingItem> StalePending,
    int OpenDataRequests = 0, int RetentionUpcoming = 0);

/// <param name="PendingDays">Kaç tam gündür bekliyor (panelde "x gündür bekliyor").</param>
public sealed record StalePendingItem(AppointmentListItem Appointment, DateTime PendingSinceUtc, int PendingDays);

public sealed record AppointmentNoteDto(Guid Id, Guid AuthorUserId, string AuthorName, string Body, DateTime CreatedAtUtc);

public sealed record AppointmentHistoryDto(
    AppointmentChange Change, AppointmentStatus? FromStatus, AppointmentStatus ToStatus,
    DateTime? OldStartUtc, DateTime? NewStartUtc, Guid? OldDentistId, Guid? NewDentistId,
    Guid? ChangedByUserId, string? ChangedByName, bool OutsideWorkingHoursConfirmed, string? Reason, DateTime AtUtc);

public sealed record AppointmentDetail(
    AppointmentListItem Appointment, string? PatientEmail, Language PatientLanguage, string? ComplaintText,
    string? CancelReason, IReadOnlyList<AppointmentNoteDto> Notes, IReadOnlyList<AppointmentHistoryDto> History,
    IReadOnlyList<string> Warnings);

/// <summary>Arayüzde gösterilecek uyarı kodları (hata değildir; i18n: <c>warnings.*</c>).</summary>
public static class AppointmentWarnings
{
    /// <summary>Hastanın e-postası yok → "Bu hastaya hatırlatma gönderilemez".</summary>
    public const string PatientNoEmail = "patient.noEmail";
}

/// <summary>
/// Randevu oluşturma/düzenleme/taşıma, durum geçişleri ve notlar.
/// Kurallar:
/// - Yönetici ve sekreter tüm hekimler için; hekim yalnızca kendi randevuları için.
/// - Aynı hekime veya üniteye çakışan randevu HİÇBİR koşulda kaydedilmez (serializable transaction içinde kontrol).
/// - Mesai/mola dışı yalnızca açık onayla (AllowOutsideWorkingHours) kaydedilir, randevu işaretlenir,
///   kim/ne zaman AppointmentStatusHistory ve AuditLog'da tutulur.
/// - İzin/tatil ve acil blokları onayla da aşılamaz (acil blok için randevu "acil" olmalıdır).
/// </summary>
public sealed class AppointmentService(IAppDbContext db, ClinicAccess access, AvailabilityService availability,
    IClock clock, IAuditLogger audit, Consent.ConsentTextService consentTexts, Notifications.NotificationOutbox outbox)
{
    public const int MaxListDays = 42;
    public const int MinDuration = 5, MaxDuration = 480;
    public static readonly TimeSpan MaxAhead = TimeSpan.FromDays(366);

    // ------------------------------------------------------------------ okuma

    public async Task<IReadOnlyList<AppointmentListItem>> ListAsync(DateTime fromUtc, DateTime toUtc, Guid? dentistId,
        Guid? unitId, bool includeCancelled, CancellationToken ct)
    {
        if (fromUtc >= toUtc || toUtc - fromUtc > TimeSpan.FromDays(MaxListDays)) throw new ValidationAppException("validation.range");
        var q = await ScopedAsync(ct);
        q = q.Where(a => a.StartUtc < toUtc && a.EndUtc > fromUtc);
        if (dentistId is { } d) q = q.Where(a => a.DentistId == d);
        if (unitId is { } u) q = q.Where(a => a.UnitId == u);
        if (!includeCancelled) q = q.Where(a => a.Status != AppointmentStatus.Cancelled);
        return await q.AsNoTracking().OrderBy(a => a.StartUtc).Select(ListProjection).ToListAsync(ct);
    }

    public const int MaxPending = 100;

    /// <summary>Onay bekleyen, başlangıcı gelmemiş tüm randevular (tarih sınırı yok; en yakın önce). Hekim yalnızca kendininkileri görür.</summary>
    public async Task<PendingAppointmentsDto> PendingAsync(CancellationToken ct)
    {
        var now = clock.UtcNow;
        var q = (await ScopedAsync(ct)).AsNoTracking().Where(a => a.Status == AppointmentStatus.Pending && a.StartUtc >= now);
        return new(await q.CountAsync(ct), await q.OrderBy(a => a.StartUtc).ThenBy(a => a.Id).Take(MaxPending).Select(ListProjection).ToListAsync(ct));
    }

    public static readonly TimeSpan StalePendingAfter = TimeSpan.FromHours(24);
    public const int MaxStalePending = 20;

    public async Task<DashboardDto> DashboardAsync(CancellationToken ct)
    {
        var q = (await ScopedAsync(ct)).AsNoTracking();
        var tz = AvailabilityService.TimeZoneFor(await availability.LoadClinicAsync(ct));
        var now = clock.UtcNow;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, tz));
        var dayStart = SlotEngine.LocalToUtc(today, TimeOnly.MinValue, tz);
        var dayEnd = SlotEngine.LocalToUtc(today.AddDays(1), TimeOnly.MinValue, tz);
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var weekStart = SlotEngine.LocalToUtc(monday, TimeOnly.MinValue, tz);
        var weekEnd = SlotEngine.LocalToUtc(monday.AddDays(7), TimeOnly.MinValue, tz);

        var todayList = await q.Where(a => a.StartUtc >= dayStart && a.StartUtc < dayEnd && a.Status != AppointmentStatus.Cancelled)
            .OrderBy(a => a.StartUtc).Select(ListProjection).ToListAsync(ct);
        var pending = await q.CountAsync(a => a.Status == AppointmentStatus.Pending && a.StartUtc >= now, ct);
        var cancelled = await q.CountAsync(a => a.Status == AppointmentStatus.Cancelled && a.StartUtc >= weekStart && a.StartUtc < weekEnd, ct);

        var staleCount = 0;
        List<StalePendingItem> stale = [];
        if (access.IsAdmin)
        {
            var cutoff = now - StalePendingAfter;
            var staleQ = q.Where(a => a.Status == AppointmentStatus.Pending && a.StartUtc >= now && a.CreatedAtUtc <= cutoff);
            staleCount = await staleQ.CountAsync(ct);
            if (staleCount > 0)
            {
                var since = await staleQ.OrderBy(a => a.CreatedAtUtc).Take(MaxStalePending)
                    .Select(a => new { a.Id, a.CreatedAtUtc }).ToListAsync(ct);
                var ids = since.Select(x => x.Id).ToList();
                var items = await q.Where(a => ids.Contains(a.Id)).Select(ListProjection).ToListAsync(ct);
                stale = since.Select(x => new StalePendingItem(items.First(i => i.Id == x.Id), x.CreatedAtUtc, (int)(now - x.CreatedAtUtc).TotalDays)).ToList();
            }
        }
        // KVKK (4.3, yalnızca yönetici): bekleyen silme talepleri ve 30 gün içinde saklama süresi dolacak hastalar (ayrıntı: Veri talepleri).
        var openRequests = 0;
        var retention = 0;
        if (access.IsAdmin)
        {
            var clinic = await availability.LoadClinicAsync(ct);
            openRequests = await db.DataSubjectRequests.CountAsync(r => r.Status == DataRequestStatus.Received, ct);
            retention = (await Privacy.DataRequestService.RetentionCandidatesAsync(db, clinic.Id, clinic.PatientDataRetentionMonths, now, ct)).Count;
        }
        return new DashboardDto(today, todayList.Count, pending, cancelled, todayList, staleCount, stale, openRequests, retention);
    }

    public async Task<AppointmentDetail> GetAsync(Guid id, CancellationToken ct)
    {
        var q = await ScopedAsync(ct);
        var a = await q.Include(x => x.Patient)
                    .Include(x => x.Notes).Include(x => x.History)
                    .FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundAppException("appointment.notFound");

        var userIds = a.Notes.Select(n => n.AuthorUserId)
            .Concat(a.History.Where(h => h.ChangedByUserId != null).Select(h => h.ChangedByUserId!.Value)).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        var item = await q.AsNoTracking().Where(x => x.Id == id).Select(ListProjection).FirstAsync(ct);
        return new AppointmentDetail(
            item, a.Patient!.Email, a.Patient.PreferredLanguage, a.ComplaintText, a.CancelReason,
            a.Notes.OrderBy(n => n.CreatedAtUtc)
                .Select(n => new AppointmentNoteDto(n.Id, n.AuthorUserId, names.GetValueOrDefault(n.AuthorUserId, ""), n.Body, n.CreatedAtUtc)).ToList(),
            a.History.OrderBy(h => h.CreatedAtUtc)
                .Select(h => new AppointmentHistoryDto(h.Change, h.FromStatus, h.ToStatus, h.OldStartUtc, h.NewStartUtc,
                    h.OldDentistId, h.NewDentistId, h.ChangedByUserId,
                    h.ChangedByUserId is { } cb ? names.GetValueOrDefault(cb) : null,
                    h.OutsideWorkingHoursConfirmed, h.Reason, h.CreatedAtUtc)).ToList(),
            a.Patient.Email is null ? [AppointmentWarnings.PatientNoEmail] : []);
    }

    public async Task<IReadOnlyList<PatientDto>> SearchPatientsAsync(string? term, CancellationToken ct)
    {
        var t = term?.Trim() ?? "";
        if (t.Length < 2) return [];
        if (t.Length > 100) throw new ValidationAppException("validation.tooLong");
        var upper = t.ToUpperInvariant();
        return await db.Patients.AsNoTracking()
            .Where(p => !p.IsAnonymized && (p.FullName.Contains(t) || (p.Phone != null && p.Phone.Contains(t))
                                            || (p.NormalizedEmail != null && p.NormalizedEmail.Contains(upper))))
            .OrderBy(p => p.FullName).Take(20)
            .Select(p => new PatientDto(p.Id, p.FullName, p.Phone, p.Email, p.PreferredLanguage)).ToListAsync(ct);
    }

    // ------------------------------------------------------------------ yazma

    public async Task<AppointmentDetail> CreateAsync(CreateAppointmentRequest r, CancellationToken ct)
    {
        await EnsureCanBookForAsync(r.DentistId, ct);
        var complaint = Validate.Optional(r.ComplaintText, "complaintText", 2000);
        var note = Validate.Optional(r.Note, "note", 2000);
        var source = r.Source ?? AppointmentSource.Staff;
        if (source == AppointmentSource.Online) throw Bad("source", "validation.invalid"); // online kayıt yalnızca hasta akışından
        if (!r.InformationNoticeConfirmed) throw Bad("informationNoticeConfirmed", "appointment.consentRequired");
        if (complaint is not null && !r.ExplicitConsent) throw Bad("complaintText", "consent.complaintRequiresConsent");
        // Seri seansı için hasta seriden gelir; yeni hasta bilgisi kabul edilmez.
        if (r.SeriesSessionId is not null && r.Patient is not null) throw Bad("patient", "series.patientMismatch");
        var newPatient = r.PatientId is null && r.SeriesSessionId is null ? BuildPatient(r.Patient) : null;

        var id = await db.InBookingTransactionAsync(access.ClinicId, async tc =>
        {
            TreatmentSeriesSession? session = null;
            if (r.SeriesSessionId is { } sid)
            {
                session = await db.TreatmentSeriesSessions.Include(x => x.Series).FirstOrDefaultAsync(x => x.Id == sid, tc)
                          ?? throw new NotFoundAppException("series.sessionNotFound");
                if (session.Series!.Status != TreatmentSeriesStatus.Active) throw new ConflictAppException("series.cancelled");
                if (session.AppointmentId is not null) throw new ConflictAppException("series.sessionAlreadyBooked");
                if (session.Series.TreatmentTypeId != r.TreatmentTypeId) throw Bad("treatmentTypeId", "series.treatmentMismatch");
                if (r.PatientId is { } given && given != session.Series.PatientId) throw Bad("patientId", "series.patientMismatch");
            }
            var patientId = r.PatientId ?? session?.Series!.PatientId ?? Guid.Empty;
            if (session is null && r.PatientId is { } pid)
            {
                if (!await db.Patients.AnyAsync(p => p.Id == pid && !p.IsAnonymized, tc)) throw new NotFoundAppException("patient.notFound");
            }
            else if (session is null)
            {
                var p = CopyPatient(newPatient!);
                db.Patients.Add(p);
                patientId = p.Id;
            }

            var (start, end, el) = await ResolveTimesAsync(r.TreatmentTypeId, r.DentistId, r.Start, r.DurationMinutes, tc);
            var (unitId, outside) = await EnsureBookableAsync(el, r.DentistId, r.UnitId, start, end, r.IsEmergency,
                r.AllowOutsideWorkingHours, null, tc);

            var a = new Appointment
            {
                PatientId = patientId, DentistId = r.DentistId, UnitId = unitId, TreatmentTypeId = r.TreatmentTypeId,
                StartUtc = start, EndUtc = end, Status = AppointmentStatus.Confirmed, Source = source,
                IsEmergency = r.IsEmergency, IsOutsideWorkingHours = outside, ComplaintText = complaint,
                CreatedByUserId = access.UserId,
            };
            db.Appointments.Add(a);
            if (session is not null) session.AppointmentId = a.Id;
            AddHistory(a, AppointmentChange.Created, null, null, outside, null);
            // Personel, kliniğin yürürlükteki metnini hastaya bildirdiğini onaylar: kayıt o sürüme bağlanır.
            var (noticeId, consentId) = await consentTexts.CurrentIdsAsync(tc);
            // Online akışla aynı: üç ayrı satır (aydınlatma, açık rıza, AI aktarımı — personel akışında AI sorulmaz → verilmedi).
            db.ConsentRecords.AddRange(Consent.ConsentTextService.Records(access.ClinicId, patientId, a.Id, ConsentChannel.Staff,
                RequireUser(), null, noticeId, consentId, explicitConsent: r.ExplicitConsent, aiTransfer: false));
            if (r.CheckupReminderConsent)
                db.ConsentRecords.Add(Consent.CheckupConsent.Record(access.ClinicId, patientId, a.Id, ConsentChannel.Staff, RequireUser(), null,
                    noticeId, granted: true));
            AuditBackdated(a, start);
            if (note is not null) db.AppointmentNotes.Add(new AppointmentNote { AppointmentId = a.Id, AuthorUserId = RequireUser(), Body = note });
            audit.Add("appointment.create", nameof(Appointment), a.Id.ToString(),
                new { a.DentistId, a.UnitId, a.StartUtc, a.EndUtc, a.IsEmergency, outsideWorkingHours = outside, source = source.ToString(),
                    checkupReminder = r.CheckupReminderConsent });
            // Hastanın e-postası varsa onay e-postası + yönetim bağlantısı (geriye dönük/başlamış randevu için gönderimde atlanır).
            if (start > clock.UtcNow) await outbox.EnqueueAsync(a, NotificationKind.AppointmentBooked, clock.UtcNow, tc);
            await db.SaveChangesAsync(tc);
            return a.Id;
        }, ct);
        await outbox.FlushAsync(ct);
        return await GetAsync(id, ct);
    }

    public Task<AppointmentDetail> UpdateAsync(Guid id, UpdateAppointmentRequest r, CancellationToken ct) =>
        ChangeScheduleAsync(id, r.Version, r.TreatmentTypeId, r.DentistId, r.UnitId, r.Start, r.DurationMinutes,
            r.IsEmergency, r.AllowOutsideWorkingHours, r.ComplaintText, updateComplaint: true, ct);

    public async Task<AppointmentDetail> MoveAsync(Guid id, MoveAppointmentRequest r, CancellationToken ct)
    {
        var a = await (await ScopedAsync(ct)).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundAppException("appointment.notFound");
        return await ChangeScheduleAsync(id, r.Version, a.TreatmentTypeId, r.DentistId ?? a.DentistId,
            r.DentistId is null || r.DentistId == a.DentistId ? (r.UnitId ?? a.UnitId) : r.UnitId,
            r.Start, (int)(a.EndUtc - a.StartUtc).TotalMinutes, a.IsEmergency, r.AllowOutsideWorkingHours,
            null, updateComplaint: false, ct);
    }

    private async Task<AppointmentDetail> ChangeScheduleAsync(Guid id, Guid version, Guid treatmentTypeId, Guid dentistId,
        Guid? unitId, DateTimeOffset startInput, int? duration, bool emergency, bool allowOutside, string? complaintText,
        bool updateComplaint, CancellationToken ct)
    {
        var complaint = updateComplaint ? Validate.Optional(complaintText, "complaintText", 2000) : null;
        await db.InBookingTransactionAsync(access.ClinicId, async tc =>
        {
            var a = await LoadForWriteAsync(id, version, tc);
            if (a.Status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed))
                throw new ConflictAppException("appointment.notEditable");
            await EnsureCanBookForAsync(dentistId, tc);

            var (start, end, el) = await ResolveTimesAsync(treatmentTypeId, dentistId, startInput, duration, tc);
            var scheduleChanged = start != a.StartUtc || end != a.EndUtc || dentistId != a.DentistId
                                  || (unitId is { } u && u != a.UnitId) || treatmentTypeId != a.TreatmentTypeId
                                  || emergency != a.IsEmergency;
            var (oldStart, oldDentist, oldEnd) = (a.StartUtc, a.DentistId, a.EndUtc);
            var outside = a.IsOutsideWorkingHours;
            if (scheduleChanged)
            {
                (var newUnit, outside) = await EnsureBookableAsync(el, dentistId, unitId, start, end, emergency, allowOutside, a.Id, tc);
                a.UnitId = newUnit;
                if (start != oldStart) AuditBackdated(a, start);
            }

            a.TreatmentTypeId = treatmentTypeId;
            a.DentistId = dentistId;
            a.StartUtc = start;
            a.EndUtc = end;
            a.IsEmergency = emergency;
            a.IsOutsideWorkingHours = outside;
            if (updateComplaint && complaint is not null && complaint != a.ComplaintText
                && !await db.ConsentRecords.AnyAsync(x => x.AppointmentId == a.Id && x.Kind == ConsentKind.ExplicitConsent && x.Granted, tc))
                throw Bad("complaintText", "consent.complaintRequiresConsent");
            if (updateComplaint) a.ComplaintText = complaint;
            Touch(a);

            var moved = oldStart != start || oldDentist != dentistId;
            AddHistory(a, moved ? AppointmentChange.Rescheduled : AppointmentChange.Updated, a.Status,
                moved ? (oldStart, oldDentist) : null, scheduleChanged && outside, null);
            audit.Add(moved ? "appointment.reschedule" : "appointment.update", nameof(Appointment), a.Id.ToString(),
                new { oldStart, a.StartUtc, a.EndUtc, oldDentist, a.DentistId, a.UnitId, outsideWorkingHours = outside });
            if (end != oldEnd) await ExtendManageLinksAsync(a, tc);
            if (moved && start > clock.UtcNow) await outbox.EnqueueAsync(a, NotificationKind.AppointmentRescheduled, clock.UtcNow, tc);
            await db.SaveChangesAsync(tc);
            return a.Id;
        }, ct);
        await outbox.FlushAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<AppointmentDetail> ChangeStatusAsync(Guid id, ChangeStatusRequest r, CancellationToken ct)
    {
        var reason = Validate.Optional(r.Reason, "reason", 500);
        await db.InBookingTransactionAsync(access.ClinicId, async tc =>
        {
            var a = await LoadForWriteAsync(id, r.Version, tc);
            var from = a.Status;
            if (from == r.Status) return a.Id;
            if (!IsAllowedTransition(from, r.Status)) throw new ConflictAppException("appointment.invalidTransition");

            // Hekim kendi randevusunu yalnızca "geldi/tamamlandı" veya "gelmedi" olarak işaretleyebilir.
            if (!access.IsFrontDesk && r.Status is not (AppointmentStatus.Completed or AppointmentStatus.NoShow))
                throw new ForbiddenAppException();
            if ((r.Status is AppointmentStatus.Completed or AppointmentStatus.NoShow) && a.StartUtc > clock.UtcNow)
                throw new ConflictAppException("appointment.notStartedYet");

            if (r.Status == AppointmentStatus.Cancelled) await CancelTrackedAsync(a, reason, NotificationKind.AppointmentCancelledByClinic, tc);
            else
            {
                a.Status = r.Status;
                Touch(a);
                AddHistory(a, AppointmentChange.StatusChanged, from, null, false, reason);
                audit.Add("appointment.status", nameof(Appointment), a.Id.ToString(), new { from = from.ToString(), to = r.Status.ToString() });
                if (from == AppointmentStatus.Pending && r.Status == AppointmentStatus.Confirmed)
                    await outbox.EnqueueAsync(a, NotificationKind.AppointmentConfirmed, clock.UtcNow, tc);
                // İç memnuniyet anketi (4.2): "Geldi" → 3 saat sonra (gece değilse); randevu başına bir kez, yakın tarihli ziyaretlerde.
                if (r.Status == AppointmentStatus.Completed && a.StartUtc >= clock.UtcNow - SatisfactionSurveyRules.MaxVisitAge)
                {
                    var tz = AvailabilityService.TimeZoneFor(await availability.LoadClinicAsync(tc));
                    await outbox.EnqueueAsync(a, NotificationKind.SatisfactionSurvey, clock.UtcNow, tc,
                        Notifications.SurveySchedule.DueAtUtc(clock.UtcNow, tz));
                }
            }
            await db.SaveChangesAsync(tc);
            return a.Id;
        }, ct);
        await outbox.FlushAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<AppointmentNoteDto> AddNoteAsync(Guid id, AddNoteRequest r, CancellationToken ct)
    {
        var body = Validate.Required(r.Body, "body", 2000);
        var q = await ScopedAsync(ct);
        if (!await q.AnyAsync(a => a.Id == id, ct)) throw new NotFoundAppException("appointment.notFound");
        var n = new AppointmentNote { AppointmentId = id, AuthorUserId = RequireUser(), Body = body };
        db.AppointmentNotes.Add(n);
        // Not içeriği audit'e yazılmaz (sağlık verisi olabilir); yalnızca işlemin kendisi.
        audit.Add("appointment.note.add", nameof(Appointment), id.ToString());
        await db.SaveChangesAsync(ct);
        var name = await db.Users.AsNoTracking().Where(u => u.Id == n.AuthorUserId).Select(u => u.FullName).FirstOrDefaultAsync(ct) ?? "";
        return new AppointmentNoteDto(n.Id, n.AuthorUserId, name, n.Body, n.CreatedAtUtc);
    }

    /// <summary>
    /// İzlenen randevuyu iptal eder (geçmiş + audit; seans bağı çözülür) ve hastaya iptal e-postasını kuyruğa ekler
    /// (<paramref name="notify"/>: hastanın mı kliniğin mi iptal ettiği metni değiştirir). Kaydetmez — çağıran işlem kaydeder
    /// ve ardından <see cref="Notifications.NotificationOutbox.FlushAsync"/> çağırır. Seri iptalinde de kullanılır.
    /// </summary>
    /// <param name="notify">Hastaya gidecek iptal e-postası; <c>null</c> → e-posta yok (silme talebi: tek sonuç e-postası, 4.3).</param>
    internal async Task CancelTrackedAsync(Appointment a, string? reason, NotificationKind? notify, CancellationToken ct)
    {
        var from = a.Status;
        a.Status = AppointmentStatus.Cancelled;
        a.CancelReason = reason;
        a.CancelledAtUtc = clock.UtcNow;
        var linked = await db.TreatmentSeriesSessions.FirstOrDefaultAsync(x => x.AppointmentId == a.Id, ct);
        if (linked is not null) linked.AppointmentId = null; // seans yeniden planlanabilir
        Touch(a);
        AddHistory(a, AppointmentChange.StatusChanged, from, null, false, reason);
        audit.Add("appointment.status", nameof(Appointment), a.Id.ToString(), new { from = from.ToString(), to = nameof(AppointmentStatus.Cancelled) });
        if (notify is { } kind && a.StartUtc > clock.UtcNow) await outbox.EnqueueAsync(a, kind, clock.UtcNow, ct);
    }

    /// <summary>
    /// Randevunun tüm yönetim bağlantıları yeni bitiş saatine kadar geçerli olur (her e-posta kendi bağlantısını taşır; taşıma
    /// sonrası eski e-postadaki bağlantı da çalışmaya devam eder).
    /// </summary>
    internal Task ExtendManageLinksAsync(Appointment a, CancellationToken ct) =>
        db.AppointmentAccessTokens.Where(t => t.AppointmentId == a.Id && t.Purpose == AccessTokenPurpose.Manage && t.RevokedAtUtc == null)
            .ExecuteUpdateAsync(u => u.SetProperty(t => t.ExpiresAtUtc, a.EndUtc), ct);

    // ------------------------------------------------------------------ kurallar

    public static bool IsAllowedTransition(AppointmentStatus from, AppointmentStatus to) => (from, to) switch
    {
        (AppointmentStatus.Pending, AppointmentStatus.Confirmed or AppointmentStatus.Cancelled) => true,
        (AppointmentStatus.Confirmed, AppointmentStatus.Cancelled or AppointmentStatus.Completed or AppointmentStatus.NoShow) => true,
        // Yanlış işaretlemenin düzeltilmesi
        (AppointmentStatus.Completed, AppointmentStatus.NoShow) => true,
        (AppointmentStatus.NoShow, AppointmentStatus.Completed) => true,
        _ => false,
    };

    /// <summary>
    /// Hekim + ünite + aralık için kesin kontrol. Ünite verilmemişse izinli ünitelerden ilk boş olan seçilir.
    /// Dönüş: atanan ünite ve randevunun mesai dışı olup olmadığı.
    /// </summary>
    private async Task<(Guid UnitId, bool Outside)> EnsureBookableAsync(Eligibility el, Guid dentistId, Guid? unitId,
        DateTime start, DateTime end, bool emergency, bool allowOutside, Guid? excludeId, CancellationToken ct)
    {
        if (!el.DentistIds.Contains(dentistId))
        {
            var hasNone = !await db.DentistTreatmentTypes.AnyAsync(x => x.DentistId == dentistId, ct);
            throw Bad("dentistId", hasNone ? "dentist.noTreatments" : "appointment.dentistNotEligible");
        }
        if (unitId is { } uid && !el.AllowedUnitIds.Contains(uid)) throw Bad("unitId", "appointment.unitNotAllowed");
        var candidates = unitId is { } only ? new[] { only } : el.AllowedUnitIds.ToArray();
        if (candidates.Length == 0) throw new ConflictAppException("appointment.noUnitAvailable");

        var clinic = await availability.LoadClinicAsync(ct);
        var tz = AvailabilityService.TimeZoneFor(clinic);
        var data = await availability.LoadAsync(start, end, [dentistId], candidates, excludeId, ct);
        var dentist = data.Dentists.Single();
        var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(start, tz));
        // Personel aynı gün içinde geriye dönük kayıt girebilir (randevusuz gelen hasta); önceki günler kapalı.
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(clock.UtcNow, tz));
        var notBefore = SlotEngine.LocalToUtc(today, TimeOnly.MinValue, tz);
        var q = new SlotQuery(localDate, tz, (int)(end - start).TotalMinutes, clinic.SlotStepMinutes,
            notBefore, emergency, el.AllowedUnitIds);
        var slot = new Interval(start, end);

        var last = SlotConflict.UnitBusy;
        foreach (var unit in data.Units.OrderBy(u => u.DisplayOrder))
        {
            var c = SlotEngine.Check(q, dentist, unit, slot);
            if (c == SlotConflict.None) return (unit.UnitId, false);
            if (c == SlotConflict.OutsideWorkingHours)
            {
                if (!allowOutside) throw new ConflictAppException("appointment.outsideWorkingHours");
                // Check'te mesai kontrolü en sondadır: buraya gelindiyse çakışma yok demektir. Yine de açıkça doğrula.
                if (SlotEngine.Check(q, dentist, unit, slot, requireWorkingHours: false) == SlotConflict.None) return (unit.UnitId, true);
            }
            last = c;
            if (c is not (SlotConflict.UnitBusy or SlotConflict.ReservedForEmergency)) break; // hekim düzeyinde: diğer üniteler fark etmez
        }
        throw Conflict(unitId is null && last == SlotConflict.UnitBusy ? null : last);
    }

    private static AppException Conflict(SlotConflict? c) => c switch
    {
        null => new ConflictAppException("appointment.noUnitAvailable"),
        SlotConflict.InPast => new ValidationAppException("appointment.inPast"),
        SlotConflict.DentistBusy => new ConflictAppException("appointment.dentistBusy"),
        SlotConflict.UnitBusy => new ConflictAppException("appointment.unitBusy"),
        SlotConflict.DentistTimeOff => new ConflictAppException("appointment.dentistTimeOff"),
        SlotConflict.ReservedForEmergency => new ConflictAppException("appointment.reservedForEmergency"),
        SlotConflict.UnitNotAllowed => new ValidationAppException("appointment.unitNotAllowed"),
        SlotConflict.OutsideWorkingHours => new ConflictAppException("appointment.outsideWorkingHours"),
        _ => new ConflictAppException("appointment.conflict"),
    };

    private async Task<(DateTime Start, DateTime End, Eligibility El)> ResolveTimesAsync(Guid treatmentTypeId, Guid dentistId,
        DateTimeOffset startInput, int? duration, CancellationToken ct)
    {
        var el = await availability.EligibilityAsync(treatmentTypeId, null, onlineOnly: false, ct);
        var minutes = duration ?? el.Treatment.DurationMinutes;
        if (minutes is < MinDuration or > MaxDuration || minutes % 5 != 0) throw Bad("durationMinutes", "validation.range");
        var start = startInput.UtcDateTime;
        if (start.Second != 0 || start.Millisecond != 0) throw Bad("start", "validation.invalid");
        if (start > clock.UtcNow + MaxAhead) throw Bad("start", "validation.range");
        if (!await db.Dentists.AnyAsync(d => d.Id == dentistId, ct)) throw new NotFoundAppException("dentist.notFound");
        return (start, start.AddMinutes(minutes), el);
    }

    private async Task<Appointment> LoadForWriteAsync(Guid id, Guid version, CancellationToken ct)
    {
        var q = await ScopedAsync(ct);
        var a = await q.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundAppException("appointment.notFound");
        // İki kişi aynı randevuyu aynı anda düzenlerse: eski sürümle gelen istek reddedilir.
        if (a.Version != version) throw new ConflictAppException("appointment.stale");
        return a;
    }

    /// <summary>Hekim rolü yalnızca kendi randevularını görür ve değiştirir; diğer personel tüm kliniği.</summary>
    private async Task<IQueryable<Appointment>> ScopedAsync(CancellationToken ct)
    {
        IQueryable<Appointment> q = db.Appointments;
        if (access.IsFrontDesk) return q;
        if (access.IsDentist && await access.CurrentDentistIdAsync(ct) is { } own) return q.Where(a => a.DentistId == own);
        throw new ForbiddenAppException();
    }

    private async Task EnsureCanBookForAsync(Guid dentistId, CancellationToken ct)
    {
        if (access.IsFrontDesk) return;
        if (access.IsDentist && await access.CurrentDentistIdAsync(ct) == dentistId) return;
        throw new ForbiddenAppException("appointment.notOwn");
    }

    private void AddHistory(Appointment a, AppointmentChange change, AppointmentStatus? from,
        (DateTime Start, Guid Dentist)? old, bool outsideConfirmed, string? reason)
    {
        db.AppointmentStatusHistory.Add(new AppointmentStatusHistory
        {
            AppointmentId = a.Id, Change = change, FromStatus = from, ToStatus = a.Status,
            OldStartUtc = old?.Start, NewStartUtc = change is AppointmentChange.Created or AppointmentChange.Rescheduled ? a.StartUtc : null,
            OldDentistId = old?.Dentist, NewDentistId = change is AppointmentChange.Created or AppointmentChange.Rescheduled ? a.DentistId : null,
            ChangedByUserId = access.UserId, OutsideWorkingHoursConfirmed = outsideConfirmed, Reason = reason,
        });
        if (outsideConfirmed)
            audit.Add("appointment.outsideWorkingHoursOverride", nameof(Appointment), a.Id.ToString(), new { a.DentistId, a.StartUtc, a.EndUtc });
    }

    /// <summary>Başlangıcı geçmişte olan her kayıt/taşıma ayrıca audit'e yazılır.</summary>
    private void AuditBackdated(Appointment a, DateTime start)
    {
        if (start < clock.UtcNow)
            audit.Add("appointment.backdated", nameof(Appointment), a.Id.ToString(), new { a.DentistId, a.StartUtc, a.EndUtc });
    }

    private void Touch(Appointment a)
    {
        a.UpdatedAtUtc = clock.UtcNow;
        a.Version = Guid.NewGuid();
    }

    private Guid RequireUser() => access.UserId ?? throw new ForbiddenAppException();

    private static Patient BuildPatient(PatientInput? p)
    {
        if (p is null) throw Bad("patient", "validation.required");
        var name = Validate.Required(p.FullName, "patient.fullName", 200);
        var phone = string.IsNullOrWhiteSpace(p.Phone) ? null : Validate.Phone(p.Phone, "patient.phone");
        var email = string.IsNullOrWhiteSpace(p.Email) ? null : Validate.Email(p.Email, "patient.email");
        if (phone is null && email is null) throw Bad("patient.phone", "patient.contactRequired");
        return new Patient
        {
            FullName = name, Phone = phone, Email = email,
            NormalizedEmail = email is null ? null : Security.NormalizeEmail(email),
            PreferredLanguage = p.Language ?? Language.Tr,
        };
    }

    // Transaction yeniden denenirse aynı nesne tekrar eklenmesin diye her denemede kopya.
    private static Patient CopyPatient(Patient p) => new()
    {
        FullName = p.FullName, Phone = p.Phone, Email = p.Email, NormalizedEmail = p.NormalizedEmail, PreferredLanguage = p.PreferredLanguage,
    };

    private static ValidationAppException Bad(string field, string code) =>
        new(code, $"{field}: {code}", new Dictionary<string, string[]> { [field] = [code] });

    private static readonly System.Linq.Expressions.Expression<Func<Appointment, AppointmentListItem>> ListProjection = a =>
        new AppointmentListItem(a.Id, a.PatientId, a.Patient!.FullName, a.Patient.Phone, a.DentistId, a.UnitId,
            a.TreatmentTypeId, a.TreatmentType!.Name, a.StartUtc, a.EndUtc, a.Status, a.Source, a.IsEmergency,
            a.IsOutsideWorkingHours, a.Version,
            a.SeriesSession != null ? a.SeriesSession.SeriesId : null,
            a.SeriesSession != null ? a.SeriesSession.SessionNo : null,
            a.SeriesSession != null ? a.SeriesSession.Series!.Sessions.Count : null);

}
