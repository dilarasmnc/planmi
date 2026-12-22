using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Appointments;
using PlanMi.Application.Common;
using PlanMi.Application.Notifications;
using PlanMi.Application.Scheduling;
using PlanMi.Domain.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Privacy;

/// <summary>Hastanın silme talebi sayfası: yalnızca klinik adı ve (varsa) açık talebin durumu/zamanı; kişisel veri yok.</summary>
public sealed record PatientDataRequestDto(string ClinicName, string? ClinicPhone, Language Language, DataRequestStatus? Status, DateTime? RequestedAtUtc);

public sealed record DataRequestFutureAppointment(DateTime StartUtc, string DentistName, LocalizedText Treatment);

public sealed record DataRequestItem(Guid Id, Guid Version, Guid PatientId, string PatientName, bool PatientAnonymized, DataRequestStatus Status,
    DateTime RequestedAtUtc, int DaysWaiting, DateTime? DecidedAtUtc, string? DecidedByName, string? RejectionReason, int CancelledAppointments,
    IReadOnlyList<DataRequestFutureAppointment> FutureAppointments);

/// <summary>Saklama süresi 30 gün içinde dolacak hasta: son randevu ve anonimleştirilmesi beklenen en erken gün (UTC).</summary>
public sealed record RetentionUpcomingItem(Guid PatientId, string PatientName, DateTime LastActivityUtc, DateTime AnonymizeOnOrAfterUtc, bool NoticeRecorded);

public sealed record DataRequestOverview(IReadOnlyList<DataRequestItem> Requests, int OpenCount,
    IReadOnlyList<RetentionUpcomingItem> RetentionUpcoming, int RetentionMonths);

public sealed record DecideDataRequest(Guid Version, string? Reason);

/// <summary>
/// Kişisel veri silme talebi akışı (4.3; CLAUDE.md → 4.3 kararları). Hasta: e-postalarındaki "verilerimin silinmesini istiyorum"
/// bağlantısı (<see cref="AccessTokenPurpose.DataRequest"/>, 365 gün) → talep (Received) + "talebiniz alındı" e-postası. Panel (yalnızca
/// yönetici): liste, kaç gündür beklediği, onay (gelecek randevular iptal + anonimleştirme + tek sonuç e-postası) veya gerekçeli red.
/// Otomatik silme yok.
/// </summary>
public sealed class DataRequestService(IAppDbContext db, IPublicClinicScope scope, ITenantContext tenant, IAuditLogger audit, IClock clock,
    AppointmentService appointments, PatientAnonymizer anonymizer, NotificationOutbox outbox, AvailabilityService availability)
{
    public const string CancelReasonCode = "dataRequest.approved";
    public const int MinRejectReason = 10;
    public const int MaxRejectReason = 1000;
    public const int MaxListed = 200;

    // ------------------------------------------------------------------ hasta (e-postadaki bağlantı)

    public async Task<PatientDataRequestDto> GetForPatientAsync(string token, CancellationToken ct)
    {
        var (_, c, p) = await EnterAsync(token, ct);
        var open = await LatestAsync(c.Id, p.Id, ct);
        return new PatientDataRequestDto(c.Name, c.Phone, p.PreferredLanguage, open?.Status, open?.CreatedAtUtc);
    }

    /// <summary>Talep oluşturur. Açık (Received) talep varsa yenisi açılmaz, mevcut döner (tekrar tıklamak güvenli).</summary>
    public async Task<PatientDataRequestDto> CreateForPatientAsync(string token, CancellationToken ct)
    {
        var (_, c, p) = await EnterAsync(token, ct);
        var open = await LatestAsync(c.Id, p.Id, ct);
        if (open is not { Status: DataRequestStatus.Received })
        {
            var now = clock.UtcNow;
            open = new DataSubjectRequest { PatientId = p.Id, Language = p.PreferredLanguage };
            db.DataSubjectRequests.Add(open);
            if (!string.IsNullOrWhiteSpace(p.Email))
                outbox.EnqueueDataRequest(open, NotificationKind.DataRequestReceived, p.Email!, p.PreferredLanguage, now);
            audit.Add("dataRequest.create", nameof(DataSubjectRequest), open.Id.ToString(), new { patientId = p.Id });
            await db.SaveChangesAsync(ct);
            await outbox.FlushAsync(ct);
        }
        return new PatientDataRequestDto(c.Name, c.Phone, p.PreferredLanguage, open.Status, open.CreatedAtUtc);
    }

    private Task<DataSubjectRequest?> LatestAsync(Guid clinicId, Guid patientId, CancellationToken ct) =>
        db.DataSubjectRequests.Where(r => r.ClinicId == clinicId && r.PatientId == patientId)
            .OrderByDescending(r => r.CreatedAtUtc).FirstOrDefaultAsync(ct);

    private async Task<(AppointmentAccessToken Token, Clinic Clinic, Patient Patient)> EnterAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 200) throw new NotFoundAppException("link.invalid");
        var hash = Security.Hash(token);
        var now = clock.UtcNow;
        var t = await db.AppointmentAccessTokens.IgnoreQueryFilters().AsNoTracking()
                    .FirstOrDefaultAsync(x => x.TokenHash == hash && x.Purpose == AccessTokenPurpose.DataRequest && x.RevokedAtUtc == null
                                              && x.ExpiresAtUtc > now, ct)
                ?? throw new NotFoundAppException("link.invalid");
        // Askıdaki klinik de talebi alır (KVKK hakkı klinik durumundan bağımsız).
        var c = await db.Clinics.AsNoTracking().FirstOrDefaultAsync(x => x.Id == t.ClinicId, ct) ?? throw new NotFoundAppException("link.invalid");
        scope.Enter(c.Id);
        var p = await db.Appointments.Where(a => a.Id == t.AppointmentId).Select(a => a.Patient!).FirstOrDefaultAsync(ct);
        if (p is null || p.IsAnonymized) throw new NotFoundAppException("link.invalid");
        return (t, c, p);
    }

    // ------------------------------------------------------------------ panel (yalnızca yönetici; kontrol controller politikasında)

    public async Task<DataRequestOverview> OverviewAsync(CancellationToken ct)
    {
        var c = await availability.LoadClinicAsync(ct);
        var tz = AvailabilityService.TimeZoneFor(c);
        var now = clock.UtcNow;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, tz));

        var rows = await db.DataSubjectRequests.AsNoTracking()
            .OrderBy(r => r.Status == DataRequestStatus.Received ? 0 : 1).ThenByDescending(r => r.CreatedAtUtc).Take(MaxListed)
            .Select(r => new { r, r.Patient!.FullName, r.Patient.IsAnonymized })
            .ToListAsync(ct);
        var deciders = rows.Where(x => x.r.DecidedByUserId != null).Select(x => x.r.DecidedByUserId!.Value).Distinct().ToList();
        var names = await db.Users.IgnoreQueryFilters().Where(u => deciders.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        var openPatients = rows.Where(x => x.r.Status == DataRequestStatus.Received).Select(x => x.r.PatientId).Distinct().ToList();
        var future = (await FutureAppointments(openPatients, now).AsNoTracking()
                .Select(a => new { a.PatientId, a.StartUtc, Dentist = a.Dentist!.FullName, Treatment = a.TreatmentType!.Name })
                .ToListAsync(ct))
            .GroupBy(a => a.PatientId).ToDictionary(g => g.Key,
                g => (IReadOnlyList<DataRequestFutureAppointment>)g.OrderBy(a => a.StartUtc)
                    .Select(a => new DataRequestFutureAppointment(a.StartUtc, a.Dentist, a.Treatment)).ToList());

        var items = rows.Select(x => new DataRequestItem(x.r.Id, x.r.Version, x.r.PatientId, x.FullName, x.IsAnonymized, x.r.Status, x.r.CreatedAtUtc,
            today.DayNumber - DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(x.r.CreatedAtUtc, tz)).DayNumber,
            x.r.DecidedAtUtc, x.r.DecidedByUserId is { } u ? names.GetValueOrDefault(u) : null, x.r.RejectionReason, x.r.CancelledAppointments,
            x.r.Status == DataRequestStatus.Received ? future.GetValueOrDefault(x.r.PatientId) ?? [] : [])).ToList();

        var upcoming = (await RetentionCandidatesAsync(db, c.Id, c.PatientDataRetentionMonths, now, ct))
            .Select(x => new RetentionUpcomingItem(x.PatientId, x.Name, x.LastActivityUtc, x.AnonymizeOnOrAfterUtc(now), x.NoticeAtUtc is not null))
            .OrderBy(x => x.AnonymizeOnOrAfterUtc).ToList();
        return new DataRequestOverview(items, items.Count(i => i.Status == DataRequestStatus.Received), upcoming, c.PatientDataRetentionMonths);
    }

    /// <summary>
    /// Onay (geri alınamaz): gelecek Pending/Confirmed randevular "veri silme talebi" koduyla iptal (ayrı e-posta yok), sonuç e-postası
    /// alıcısı satıra yazılır, hasta anonimleştirilir, talep Completed. Tek işlem.
    /// </summary>
    public async Task<DataRequestItem> ApproveAsync(Guid id, DecideDataRequest r, CancellationToken ct)
    {
        var c = await availability.LoadClinicAsync(ct);
        var userId = tenant.UserId ?? throw new ForbiddenAppException();
        await db.InBookingTransactionAsync(c.Id, async tc =>
        {
            var req = await LoadOpenAsync(id, r.Version, tc);
            var now = clock.UtcNow;
            var p = await db.Patients.FirstAsync(x => x.Id == req.PatientId, tc);
            var future = await FutureAppointments([p.Id], now).ToListAsync(tc);
            foreach (var a in future) await appointments.CancelTrackedAsync(a, CancelReasonCode, null, tc);
            req.Status = DataRequestStatus.Approved;
            req.DecidedAtUtc = now;
            req.DecidedByUserId = userId;
            req.CancelledAppointments = future.Count;
            if (!string.IsNullOrWhiteSpace(p.Email))
                outbox.EnqueueDataRequest(req, NotificationKind.DataRequestCompleted, p.Email!, req.Language, now);
            audit.Add("dataRequest.approve", nameof(DataSubjectRequest), req.Id.ToString(), new { cancelledAppointments = future.Count });
            await db.SaveChangesAsync(tc);
            await anonymizer.AnonymizeAsync(c.Id, p.Id, "dataRequest", now, tc);
            req.Status = DataRequestStatus.Completed;
            req.CompletedAtUtc = now;
            req.Version = Guid.NewGuid();
            await db.SaveChangesAsync(tc);
            return req.Id;
        }, ct);
        await outbox.FlushAsync(ct);
        return await ItemAsync(id, ct);
    }

    public async Task<DataRequestItem> RejectAsync(Guid id, DecideDataRequest r, CancellationToken ct)
    {
        var reason = Validate.Required(r.Reason, "reason", MaxRejectReason);
        if (reason.Length < MinRejectReason)
            throw new ValidationAppException("dataRequest.reasonTooShort", "reason: dataRequest.reasonTooShort",
                new Dictionary<string, string[]> { ["reason"] = ["dataRequest.reasonTooShort"] });
        var userId = tenant.UserId ?? throw new ForbiddenAppException();
        var req = await LoadOpenAsync(id, r.Version, ct);
        var now = clock.UtcNow;
        req.Status = DataRequestStatus.Rejected;
        req.DecidedAtUtc = now;
        req.DecidedByUserId = userId;
        req.RejectionReason = reason;
        req.Version = Guid.NewGuid();
        var email = await db.Patients.Where(x => x.Id == req.PatientId).Select(x => x.Email).FirstAsync(ct);
        if (!string.IsNullOrWhiteSpace(email)) outbox.EnqueueDataRequest(req, NotificationKind.DataRequestRejected, email!, req.Language, now);
        audit.Add("dataRequest.reject", nameof(DataSubjectRequest), req.Id.ToString());
        await db.SaveChangesAsync(ct);
        await outbox.FlushAsync(ct);
        return await ItemAsync(id, ct);
    }

    private async Task<DataSubjectRequest> LoadOpenAsync(Guid id, Guid version, CancellationToken ct)
    {
        var req = await db.DataSubjectRequests.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundAppException("dataRequest.notFound");
        if (req.Status != DataRequestStatus.Received) throw new ConflictAppException("dataRequest.decided");
        if (req.Version != version) throw new ConflictAppException("dataRequest.stale");
        return req;
    }

    private async Task<DataRequestItem> ItemAsync(Guid id, CancellationToken ct) =>
        (await OverviewAsync(ct)).Requests.FirstOrDefault(x => x.Id == id) ?? throw new NotFoundAppException("dataRequest.notFound");

    private IQueryable<Appointment> FutureAppointments(IReadOnlyCollection<Guid> patientIds, DateTime now) =>
        db.Appointments.Where(a => patientIds.Contains(a.PatientId) && a.StartUtc > now
                                   && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed));

    // ------------------------------------------------------------------ saklama süresi (panel uyarısı + gece işi ortak)

    /// <summary>Son etkinlik = hastanın en son randevusunun başlangıcı (her durum), randevusu yoksa kayıt zamanı.</summary>
    public sealed record RetentionCandidate(Guid PatientId, string Name, DateTime LastActivityUtc, DateTime DueUtc, DateTime? NoticeAtUtc)
    {
        /// <summary>Anonimleştirmenin en erken günü: süre dolmuş ve duyurunun üzerinden 30 gün geçmiş olmalı (duyuru yoksa bugünden 30 gün).</summary>
        public DateTime AnonymizeOnOrAfterUtc(DateTime now)
        {
            var notice = (NoticeAtUtc ?? now).AddDays(DataRetention.RetentionNoticeDays);
            return DueUtc > notice ? DueUtc : notice;
        }
    }

    /// <summary>
    /// Saklama süresi <see cref="DataRetention.RetentionNoticeDays"/> gün içinde dolan (veya dolmuş) anonimleştirilmemiş hastalar.
    /// Tenant filtresi yerine açık klinik koşulu (gece işi de kullanır).
    /// </summary>
    public static async Task<List<RetentionCandidate>> RetentionCandidatesAsync(IAppDbContext db, Guid clinicId, int months, DateTime now,
        CancellationToken ct)
    {
        var horizon = now.AddDays(DataRetention.RetentionNoticeDays);
        var lastBefore = horizon.AddMonths(-months).AddDays(1); // ay aritmetiği tam tersinir değil: geniş al, aşağıda kesin süz
        var rows = await db.Patients.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.ClinicId == clinicId && !p.IsAnonymized)
            .Select(p => new
            {
                p.Id, p.FullName, p.RetentionNoticeAtUtc,
                Last = db.Appointments.IgnoreQueryFilters().Where(a => a.ClinicId == clinicId && a.PatientId == p.Id)
                    .Max(a => (DateTime?)a.StartUtc) ?? p.CreatedAtUtc,
            })
            .Where(x => x.Last < lastBefore)
            .ToListAsync(ct);
        return rows.Select(x => new RetentionCandidate(x.Id, x.FullName, x.Last, x.Last.AddMonths(months), x.RetentionNoticeAtUtc))
            .Where(x => x.DueUtc <= horizon).ToList();
    }
}
