using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Consent;

/// <summary>
/// 6 aylık kontrol hatırlatması onayı (4.1). Ticari elektronik ileti sayılabileceği için önceden onay gerekir: hasta randevu
/// alırken (veya personel formunda) "Kontrol zamanım geldiğinde e-posta ile hatırlatılmak istiyorum" kutusunu işaretlerse
/// Granted=true satırı yazılır; e-postadaki bağlantıyla Granted=false. Hastanın güncel tercihi <b>en son</b> satırdır.
/// Kutunun işaretsiz bırakılması tercihi değiştirmez (varsayılan işaretsiz bir kutu açık bir irade beyanı değildir).
/// Sorgular tenant filtresini atlar ve her zaman ClinicId ile süzer (zamanlanmış iş ve herkese açık bağlantı için).
/// </summary>
public static class CheckupConsent
{
    /// <summary>Onayı yürürlükte olan hastalar (en son kaydı Granted).</summary>
    public static IQueryable<Guid> ConsentingPatients(IAppDbContext db, Guid clinicId) =>
        db.ConsentRecords.IgnoreQueryFilters()
            .Where(r => r.ClinicId == clinicId && r.Kind == ConsentKind.CheckupReminder && r.Granted
                        && !db.ConsentRecords.IgnoreQueryFilters().Any(o => o.ClinicId == clinicId && o.PatientId == r.PatientId
                            && o.Kind == ConsentKind.CheckupReminder && o.CreatedAtUtc > r.CreatedAtUtc))
            .Select(r => r.PatientId);

    public static Task<bool> HasAsync(IAppDbContext db, Guid clinicId, Guid patientId, CancellationToken ct) =>
        ConsentingPatients(db, clinicId).AnyAsync(id => id == patientId, ct);

    public static ConsentRecord Record(Guid clinicId, Guid patientId, Guid? appointmentId, ConsentChannel channel, Guid? userId,
        string? ip, Guid noticeTextId, bool granted) => new()
    {
        ClinicId = clinicId, PatientId = patientId, AppointmentId = appointmentId, Channel = channel, RecordedByUserId = userId,
        IpAddress = ip, Kind = ConsentKind.CheckupReminder, Granted = granted, ConsentTextId = noticeTextId,
    };
}
