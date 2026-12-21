using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Common;
using PlanMi.Application.Consent;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Booking;

public sealed record UnsubscribeResult(string ClinicName, string? ClinicPhone);

/// <summary>
/// E-postadaki tek amaçlı hasta bağlantıları (giriş yok). Belirteç yalnızca hash'iyle aranır; amacı tutmayan, süresi dolmuş veya
/// iptal edilmiş belirteç ve askıdaki klinik 404 <c>link.invalid</c>. Belirteç adreste değil <c>X-Appointment-Token</c> başlığında gelir.
/// </summary>
public sealed class PatientLinkService(IAppDbContext db, IPublicClinicScope scope, ITenantContext tenant, IAuditLogger audit,
    IClock clock, ConsentTextService consentTexts)
{
    /// <summary>
    /// Kontrol hatırlatmalarını tek tıkla durdurur: hastanın en son tercihi "hayır" olur (yeni CheckupReminder satırı, Granted=false).
    /// Tekrar tıklamak güvenlidir (zaten kapalıysa yeni satır yazılmaz). Randevu bilgisi döndürmez.
    /// </summary>
    public async Task<UnsubscribeResult> UnsubscribeCheckupAsync(string token, CancellationToken ct)
    {
        var (t, c) = await EnterAsync(token, AccessTokenPurpose.Unsubscribe, ct);
        var patientId = await db.Appointments.Where(a => a.Id == t.AppointmentId).Select(a => a.PatientId).FirstAsync(ct);
        if (await CheckupConsent.HasAsync(db, c.Id, patientId, ct))
        {
            var (noticeId, _) = await consentTexts.CurrentIdsAsync(ct);
            db.ConsentRecords.Add(CheckupConsent.Record(c.Id, patientId, t.AppointmentId, ConsentChannel.Online, null, tenant.IpAddress,
                noticeId, granted: false));
            audit.Add("patient.checkupReminder.optOut", nameof(Patient), patientId.ToString());
            await db.SaveChangesAsync(ct);
        }
        return new UnsubscribeResult(c.Name, c.Phone);
    }

    private async Task<(AppointmentAccessToken Token, Clinic Clinic)> EnterAsync(string token, AccessTokenPurpose purpose, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 200) throw new NotFoundAppException("link.invalid");
        var hash = Security.Hash(token);
        var now = clock.UtcNow;
        var t = await db.AppointmentAccessTokens.IgnoreQueryFilters().AsNoTracking()
                    .FirstOrDefaultAsync(x => x.TokenHash == hash && x.Purpose == purpose && x.RevokedAtUtc == null && x.ExpiresAtUtc > now, ct)
                ?? throw new NotFoundAppException("link.invalid");
        var c = await db.Clinics.AsNoTracking().FirstOrDefaultAsync(x => x.Id == t.ClinicId && x.Status == ClinicStatus.Active, ct)
                ?? throw new NotFoundAppException("link.invalid");
        scope.Enter(c.Id);
        return (t, c);
    }
}
