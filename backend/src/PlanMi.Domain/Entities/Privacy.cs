using PlanMi.Domain.Common;
using PlanMi.Domain.Enums;

namespace PlanMi.Domain.Entities;

/// <summary>
/// Hastanın kişisel veri silme talebi (KVKK md. 11; 4.3). Hasta e-postasındaki güvenli bağlantıyla oluşturur; klinik panelinde
/// listelenir; yönetici onaylarsa gelecek randevular iptal edilir ve hasta anonimleştirilir (<see cref="DataRequestStatus.Completed"/>),
/// reddederse gerekçe yazılır. Sonuç hastaya e-postayla bildirilir. Otomatik silme yok: 7. günde yöneticiye hatırlatma, 20. günde
/// süper admine bildirim (gece işi). CreatedAtUtc = talep zamanı.
/// </summary>
public class DataSubjectRequest : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public Guid PatientId { get; set; }
    public Patient? Patient { get; set; }
    public DataRequestStatus Status { get; set; } = DataRequestStatus.Received;
    public Language Language { get; set; } = Language.Tr;

    public DateTime? DecidedAtUtc { get; set; }
    public Guid? DecidedByUserId { get; set; }
    /// <summary>Red gerekçesi (hastaya e-postayla gider).</summary>
    public string? RejectionReason { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    /// <summary>Onayla birlikte iptal edilen gelecek randevu sayısı (hastaya giden e-postada yazılır).</summary>
    public int CancelledAppointments { get; set; }

    public DateTime? AdminReminderSentAtUtc { get; set; }
    public DateTime? SuperAdminNotifiedAtUtc { get; set; }

    /// <summary>İyimser eşzamanlılık (iki yönetici aynı anda karar veremez).</summary>
    public Guid Version { get; set; } = Guid.NewGuid();
}

/// <summary>
/// Zamanlanmış iş çalıştırma kaydı (platform düzeyi, klinik verisi değil). Süper admin panelinde son çalıştırmalar. Sayılar kalem başına
/// JSON (<c>CountsJson</c>); hatalar yalnızca adım ve hata türü (kişisel veri yok).
/// </summary>
public class JobRun : Entity
{
    public string Job { get; set; } = "";
    public bool DryRun { get; set; }
    public JobTrigger Trigger { get; set; }
    public DateTime? FinishedAtUtc { get; set; }
    public string CountsJson { get; set; } = "{}";
    public int ErrorCount { get; set; }
    public string? Errors { get; set; }
    /// <summary>Elle başlatanın kullanıcı kimliği (zamanlanmışta boş).</summary>
    public Guid? StartedByUserId { get; set; }
}
