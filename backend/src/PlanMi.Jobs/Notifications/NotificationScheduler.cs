using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Jobs.Notifications;

/// <summary>
/// Zamanı gelen hatırlatmaları kuyruğa ekler (her çalıştırmada; tekrar anahtarı aynı hatırlatmanın iki kez eklenmesini önler).
/// Kuralları tek yerde:
/// <list type="bullet">
/// <item><b>24 saat:</b> onaylı randevu, başlangıca 2–24 saat kala. Saat başlangıçtan 24 saatten az önce belirlendiyse (yeni alınan
/// veya taşınan randevu) gönderilmez: hasta zaten onay/değişiklik e-postası aldı.</item>
/// <item><b>2 saat:</b> klinik ayarı açıksa, onaylı randevu, başlangıca 0–2 saat kala; saat 2 saatten az önce belirlendiyse gönderilmez.</item>
/// <item><b>Sonraki seans:</b> aktif seride randevusu olmayan seansın planlanan gününe 7 gün veya daha az kala, klinik saatiyle 10:00–20:00.</item>
/// <item><b>6 ay kontrol:</b> klinik ayarı açıksa; son tamamlanan randevunun üzerinden 6–7 ay geçmiş, gelecekte randevusu olmayan hasta;
/// klinik saatiyle 10:00–20:00. 7 aydan eski ziyaretler için gönderilmez (ilk kurulumda geçmişe dönük toplu e-posta olmaz).</item>
/// </list>
/// Hasta e-postası yoksa veya hasta anonimleştirildiyse hiçbiri eklenmez. Randevu taşınırsa yeni saat için yeni hatırlatma oluşur;
/// eskisi gönderimde atlanır.
/// </summary>
public sealed class NotificationScheduler(IServiceScopeFactory scopes, IClock clock, ILogger<NotificationScheduler> log)
{
    public static readonly TimeSpan Lead24 = TimeSpan.FromHours(24), Lead2 = TimeSpan.FromHours(2);
    public const int NextSessionLeadDays = 7;
    public const int DayStartHour = 10, DayEndHour = 20;

    public Task<int> ScheduleAsync(CancellationToken ct) => ScheduleAsync(clock.UtcNow, ct);

    public async Task<int> ScheduleAsync(DateTime now, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        db.DisableTenantGuard();
        var clinics = await db.Clinics.AsNoTracking().Where(c => c.Status == ClinicStatus.Active).ToListAsync(ct);
        var added = 0;
        foreach (var c in clinics)
        {
            var candidates = new List<Notification>();
            candidates.AddRange(await RemindersAsync(db, c, now, ct));
            var localHour = ClinicTime.Local(c, now).Hour;
            if (localHour is >= DayStartHour and < DayEndHour)
            {
                candidates.AddRange(await NextSessionsAsync(db, c, now, ct));
                if (c.CheckupReminderEnabled) candidates.AddRange(await CheckupsAsync(db, c, now, ct));
            }
            added += await AddNewAsync(db, candidates, ct);
        }
        return added;
    }

    private static async Task<List<Notification>> RemindersAsync(IAppDbContext db, Clinic c, DateTime now, CancellationToken ct)
    {
        var until = now + Lead24;
        var rows = await db.Appointments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.ClinicId == c.Id && a.Status == AppointmentStatus.Confirmed && a.StartUtc > now && a.StartUtc <= until
                        && a.Patient!.Email != null && !a.Patient.IsAnonymized)
            .Select(a => new
            {
                a.Id, a.PatientId, a.StartUtc, a.Patient!.Email, a.Patient.PreferredLanguage,
                // Saatin en son belirlendiği an: oluşturma veya son taşıma.
                ScheduledAt = a.History.Where(h => h.Change == AppointmentChange.Created || h.Change == AppointmentChange.Rescheduled)
                    .Max(h => (DateTime?)h.CreatedAtUtc) ?? a.CreatedAtUtc,
            })
            .ToListAsync(ct);
        var list = new List<Notification>();
        foreach (var a in rows)
        {
            var left = a.StartUtc - now;
            NotificationKind? kind = null;
            if (left > Lead2 && a.StartUtc - a.ScheduledAt >= Lead24) kind = NotificationKind.Reminder24h;
            else if (left <= Lead2 && c.Reminder2hEnabled && a.StartUtc - a.ScheduledAt >= Lead2) kind = NotificationKind.Reminder2h;
            if (kind is not { } k) continue;
            list.Add(new Notification
            {
                ClinicId = c.Id, Kind = k, AppointmentId = a.Id, PatientId = a.PatientId, AppointmentStartUtc = a.StartUtc,
                Recipient = a.Email!, Language = a.PreferredLanguage, DueAtUtc = now,
                DedupKey = $"{(k == NotificationKind.Reminder24h ? "r24" : "r2")}:{a.Id:N}:{a.StartUtc:yyyyMMddHHmm}",
            });
        }
        return list;
    }

    private static async Task<List<Notification>> NextSessionsAsync(IAppDbContext db, Clinic c, DateTime now, CancellationToken ct)
    {
        var today = ClinicTime.Today(c, now);
        var last = today.AddDays(NextSessionLeadDays);
        var rows = await db.TreatmentSeriesSessions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.ClinicId == c.Id && s.AppointmentId == null && s.PlannedDate >= today && s.PlannedDate <= last
                        && s.Series!.Status == TreatmentSeriesStatus.Active
                        && s.Series.Patient!.Email != null && !s.Series.Patient.IsAnonymized)
            .Select(s => new { s.Id, s.PlannedDate, s.Series!.PatientId, s.Series.Patient!.Email, s.Series.Patient.PreferredLanguage })
            .ToListAsync(ct);
        return rows.Select(s => new Notification
        {
            ClinicId = c.Id, Kind = NotificationKind.NextSessionReminder, SeriesSessionId = s.Id, PatientId = s.PatientId,
            Recipient = s.Email!, Language = s.PreferredLanguage, DueAtUtc = now,
            DedupKey = $"ns:{s.Id:N}:{s.PlannedDate:yyyyMMdd}", // seans yeniden planlanırsa yeni hatırlatma
        }).ToList();
    }

    private static async Task<List<Notification>> CheckupsAsync(IAppDbContext db, Clinic c, DateTime now, CancellationToken ct)
    {
        var (from, to) = (now.AddMonths(-7), now.AddMonths(-6));
        var lastVisits = await db.Appointments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.ClinicId == c.Id && a.Status == AppointmentStatus.Completed)
            .GroupBy(a => a.PatientId)
            .Select(g => new { PatientId = g.Key, Last = g.Max(a => a.StartUtc) })
            .Where(x => x.Last > from && x.Last <= to)
            .ToListAsync(ct);
        if (lastVisits.Count == 0) return [];
        var ids = lastVisits.Select(x => x.PatientId).ToList();
        var busy = await db.Appointments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.ClinicId == c.Id && ids.Contains(a.PatientId) && a.StartUtc > now
                        && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed))
            .Select(a => a.PatientId).Distinct().ToListAsync(ct);
        // Yalnızca kontrol hatırlatmasına onay veren (en son tercihi "evet" olan) hastalar.
        var consenting = Application.Consent.CheckupConsent.ConsentingPatients(db, c.Id);
        var patients = await db.Patients.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.ClinicId == c.Id && ids.Contains(p.Id) && p.Email != null && !p.IsAnonymized && consenting.Contains(p.Id))
            .Select(p => new { p.Id, p.Email, p.PreferredLanguage }).ToListAsync(ct);
        var last = lastVisits.ToDictionary(x => x.PatientId, x => x.Last);
        return patients.Where(p => !busy.Contains(p.Id)).Select(p => new Notification
        {
            ClinicId = c.Id, Kind = NotificationKind.CheckupReminder, PatientId = p.Id, Recipient = p.Email!, Language = p.PreferredLanguage,
            DueAtUtc = now, DedupKey = $"cu:{p.Id:N}:{last[p.Id]:yyyyMMddHHmm}", // son ziyaret başına bir kez
        }).ToList();
    }

    private async Task<int> AddNewAsync(IAppDbContext db, List<Notification> candidates, CancellationToken ct)
    {
        if (candidates.Count == 0) return 0;
        var keys = candidates.Select(n => n.DedupKey).ToList();
        var existing = await db.Notifications.IgnoreQueryFilters().Where(n => keys.Contains(n.DedupKey)).Select(n => n.DedupKey).ToListAsync(ct);
        var fresh = candidates.Where(n => !existing.Contains(n.DedupKey)).DistinctBy(n => n.DedupKey).ToList();
        if (fresh.Count == 0) return 0;
        db.Notifications.AddRange(fresh);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex)
        {
            // Eşzamanlı başka bir çalıştırma aynı anahtarı ekledi: benzersiz indeks ikinci kaydı engeller; bir sonraki turda tekrar bakılır.
            log.LogWarning("Reminder scheduling conflict: {Error}", SafeLog.Describe(ex));
            foreach (var n in fresh) db.Notifications.Remove(n);
            return 0;
        }
        return fresh.Count;
    }
}

/// <summary>Bildirim işi (Functions zamanlayıcısı ve geliştirmede API içi çalıştırıcı aynı girişi kullanır): önce zamanla, sonra gönder.</summary>
public sealed class NotificationJob(NotificationScheduler scheduler, NotificationDispatcher dispatcher, ILogger<NotificationJob> log)
{
    public async Task RunAsync(CancellationToken ct)
    {
        var scheduled = await scheduler.ScheduleAsync(ct);
        var sent = await dispatcher.DispatchAsync(null, ct);
        if (scheduled > 0 || sent > 0) log.LogInformation("Notifications: {Scheduled} scheduled, {Sent} sent.", scheduled, sent);
    }
}
