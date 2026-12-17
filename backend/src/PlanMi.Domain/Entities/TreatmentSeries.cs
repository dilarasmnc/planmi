using PlanMi.Domain.Common;
using PlanMi.Domain.Enums;

namespace PlanMi.Domain.Entities;

/// <summary>
/// Çok seanslı tedavi (ör. kanal tedavisi 3 seans). Seanslar planlanan tarihlerle oluşur; her seans hemen veya
/// sonradan bir randevuya bağlanır. "Tamamlandı" durumu saklanmaz: tüm seansların randevusu Completed ise hesaplanır.
/// </summary>
public class TreatmentSeries : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public Guid PatientId { get; set; }
    public Patient? Patient { get; set; }
    public Guid TreatmentTypeId { get; set; }
    public TreatmentType? TreatmentType { get; set; }
    /// <summary>Sorumlu hekim (seanslar uygun başka hekime de verilebilir).</summary>
    public Guid DentistId { get; set; }
    public int IntervalDays { get; set; }
    public TreatmentSeriesStatus Status { get; set; } = TreatmentSeriesStatus.Active;
    public Guid? CreatedByUserId { get; set; }
    public DateTime? CancelledAtUtc { get; set; }
    public List<TreatmentSeriesSession> Sessions { get; set; } = new();
}

public class TreatmentSeriesSession : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public Guid SeriesId { get; set; }
    public TreatmentSeries? Series { get; set; }
    public int SessionNo { get; set; }
    /// <summary>Klinik saat dilimindeki planlanan gün; "sonraki seansınızı planlayın" hatırlatması buna bakar (4. aşama).</summary>
    public DateOnly PlannedDate { get; set; }
    /// <summary>Bağlı randevu. Randevu iptal edilirse bağlantı kaldırılır ve seans yeniden planlanabilir.</summary>
    public Guid? AppointmentId { get; set; }
    public Appointment? Appointment { get; set; }
}
