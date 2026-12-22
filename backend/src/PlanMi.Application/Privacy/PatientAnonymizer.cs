using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Privacy;

/// <summary>Anonimleştirmede kalem başına değişen kayıt sayısı (kişisel veri içermez; audit ve iş özeti için).</summary>
public sealed record AnonymizationCounts(int Appointments, int Notes, int SurveyComments, int Notifications, int AuditEntries,
    int ConsentRecords, int VerificationCodes, int AccessTokens);

/// <summary>
/// Hastayı geri alınamaz biçimde anonimleştirir: CLAUDE.md → "Kişisel veri envanteri" satır 1–11 (tek yer). Silme talebi onayı ve
/// saklama süresi dolan hasta (gece işi) aynı yolu kullanır. Randevu satırları, durumları, zamanları ve anket puanları kalır; bu yüzden
/// rapor istatistikleri değişmez. Çağıranın işlemi içinde çalışır (toplu güncellemeler hemen yazılır, hasta kaydı SaveChanges ile).
/// Tenant filtresi yerine açık klinik koşulu kullanır (gece işinde kullanıcı bağlamı yok).
/// </summary>
public sealed class PatientAnonymizer(IAppDbContext db, IAuditLogger audit)
{
    public const string AnonymousName = "Anonim hasta";

    /// <summary>İptal/geçmiş nedenlerinde kalan sistem kodları; serbest metin (personel veya hasta yazısı) silinir.</summary>
    public static readonly string[] ReasonCodes = ["patient.cancelled", "series.cancelled", "dataRequest.approved"];

    /// <summary>Serbest metni atar, yalnızca bilinen sistem kodunu bırakır ("patient.cancelled: …" → "patient.cancelled").</summary>
    public static string? CodeOnly(string? reason) =>
        reason is null ? null : ReasonCodes.FirstOrDefault(c => reason == c || reason.StartsWith(c + ":", StringComparison.Ordinal));

    /// <param name="reason">Audit için neden: <c>dataRequest</c> veya <c>retention</c>.</param>
    public async Task<AnonymizationCounts> AnonymizeAsync(Guid clinicId, Guid patientId, string reason, DateTime now, CancellationToken ct)
    {
        var p = await db.Patients.IgnoreQueryFilters().FirstAsync(x => x.Id == patientId && x.ClinicId == clinicId, ct);
        var normalizedEmail = p.NormalizedEmail;

        var appts = db.Appointments.IgnoreQueryFilters().Where(a => a.ClinicId == clinicId && a.PatientId == patientId);
        var apptIds = await appts.Select(a => a.Id).ToListAsync(ct);

        // 2, 5: şikâyet metni ve serbest metin iptal nedeni (kod kalır; bellekte ayıklanır: kod listesi SQL'e çevrilmez).
        var tracked = await appts.ToListAsync(ct);
        foreach (var a in tracked)
        {
            a.ComplaintText = null;
            a.CancelReason = CodeOnly(a.CancelReason);
        }
        var history = await db.AppointmentStatusHistory.IgnoreQueryFilters()
            .Where(h => h.ClinicId == clinicId && apptIds.Contains(h.AppointmentId) && h.Reason != null).ToListAsync(ct);
        foreach (var h in history) h.Reason = CodeOnly(h.Reason);

        // 3: anket yorumu (puan kalır).
        var comments = await db.SatisfactionSurveys.IgnoreQueryFilters()
            .Where(s => s.ClinicId == clinicId && s.PatientId == patientId && s.Comment != null)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.Comment, (string?)null), ct);

        // 4: randevu notları.
        var notes = await db.AppointmentNotes.IgnoreQueryFilters()
            .Where(n => n.ClinicId == clinicId && apptIds.Contains(n.AppointmentId)).ExecuteDeleteAsync(ct);

        // 6: bildirim alıcısı; bekleyenler atlanır. Silme talebi sonuç e-postası hariç (alıcı ona yazıldı; 30 gün sonra gece işi siler).
        var notifications = db.Notifications.IgnoreQueryFilters().Where(n => n.ClinicId == clinicId && n.PatientId == patientId
            && n.Kind != NotificationKind.DataRequestCompleted && n.Kind != NotificationKind.DataRequestRejected
            && n.Kind != NotificationKind.DataRequestReceived);
        await notifications.Where(n => n.Status == NotificationStatus.Pending || n.Status == NotificationStatus.Processing)
            .ExecuteUpdateAsync(u => u.SetProperty(n => n.Status, NotificationStatus.Skipped)
                .SetProperty(n => n.LastError, "patient.anonymized").SetProperty(n => n.LockedUntilUtc, (DateTime?)null), ct);
        var recipients = await notifications.Where(n => n.Recipient != "").ExecuteUpdateAsync(u => u.SetProperty(n => n.Recipient, ""), ct);

        // 7, 8: audit — eski telefon/dil değerleri ve hastanın kendi işlemlerindeki IP (personel kayıtlarına dokunulmaz).
        var pid = patientId.ToString();
        var requestIds = await db.DataSubjectRequests.IgnoreQueryFilters().Where(r => r.ClinicId == clinicId && r.PatientId == patientId)
            .Select(r => r.Id).ToListAsync(ct);
        var apptKeys = apptIds.Concat(requestIds).Select(x => x.ToString()).ToList(); // randevu ve silme talebi kayıtları
        var auditValues = await db.AuditLogs.Where(l => l.ClinicId == clinicId && l.Action == "patient.online.update" && l.EntityId == pid && l.Details != null)
            .ExecuteUpdateAsync(u => u.SetProperty(l => l.Details, "{\"redacted\":true}"), ct);
        var auditIps = await db.AuditLogs.Where(l => l.ClinicId == clinicId && l.ActorUserId == null && l.IpAddress != null
                && (l.EntityId == pid || apptKeys.Contains(l.EntityId!)))
            .ExecuteUpdateAsync(u => u.SetProperty(l => l.IpAddress, (string?)null), ct);

        // 9: onay kayıtları kalır, IP silinir.
        var consents = await db.ConsentRecords.IgnoreQueryFilters()
            .Where(r => r.ClinicId == clinicId && r.PatientId == patientId && r.IpAddress != null)
            .ExecuteUpdateAsync(u => u.SetProperty(r => r.IpAddress, (string?)null), ct);

        // 10: hastanın e-postasına ait doğrulama kodları.
        var codes = normalizedEmail is null ? 0 : await db.EmailVerificationCodes.IgnoreQueryFilters()
            .Where(c => c.ClinicId == clinicId && c.NormalizedEmail == normalizedEmail).ExecuteDeleteAsync(ct);

        // 11: bağlantı belirteçleri (e-postalardaki bağlantılar artık çalışmaz).
        var tokens = await db.AppointmentAccessTokens.IgnoreQueryFilters()
            .Where(t => t.ClinicId == clinicId && apptIds.Contains(t.AppointmentId)).ExecuteDeleteAsync(ct);

        // 1: kimlik ve iletişim.
        p.FullName = AnonymousName;
        p.Phone = null;
        p.Email = null;
        p.NormalizedEmail = null;
        p.IsAnonymized = true;
        p.AnonymizedAtUtc = now;
        p.RetentionNoticeAtUtc = null;

        var counts = new AnonymizationCounts(tracked.Count, notes, comments, recipients, auditValues + auditIps, consents, codes, tokens);
        audit.Add("patient.anonymize", nameof(Patient), pid, new { reason, counts }, clinicId);
        await db.SaveChangesAsync(ct);
        return counts;
    }
}
