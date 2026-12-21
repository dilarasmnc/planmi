using PlanMi.Domain.Common;
using PlanMi.Domain.Enums;

namespace PlanMi.Domain.Entities;

public class Clinic : Entity
{
    public string Name { get; set; } = "";
    /// <summary>Public sayfa adresi: /klinik/{slug}</summary>
    public string Slug { get; set; } = "";
    public ClinicType ClinicType { get; set; } = ClinicType.Dental;
    public ClinicStatus Status { get; set; } = ClinicStatus.Active;
    public string TimeZoneId { get; set; } = "Europe/Istanbul";
    public Language DefaultLanguage { get; set; } = Language.Tr;

    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? District { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    // --- Klinik ayarları ---
    public int SlotStepMinutes { get; set; } = 15;
    public bool OnlineBookingAutoConfirm { get; set; } = true;
    public int PatientChangeDeadlineHours { get; set; } = 24;
    public bool Reminder2hEnabled { get; set; } = true;
    /// <summary>Son tamamlanan randevudan 6 ay sonra "kontrol zamanı" e-postası (4.1).</summary>
    /// Varsayılan kapalı; açıkken bile yalnızca onay veren hastalara gider (ConsentKind.CheckupReminder).
    public bool CheckupReminderEnabled { get; set; }
    /// <summary>Online randevu en az bu kadar saat sonrası için alınabilir.</summary>
    public int OnlineBookingMinLeadHours { get; set; } = 2;
    /// <summary>Online randevu en fazla bu kadar gün sonrası için alınabilir.</summary>
    public int OnlineBookingMaxDaysAhead { get; set; } = 60;

    // --- KVKK saklama ayarları ---
    /// <summary>Son randevudan bu kadar ay sonra hasta kimlik verisi anonimleştirilir.</summary>
    public int PatientDataRetentionMonths { get; set; } = 120;
    /// <summary>Şikâyet metinleri bu kadar gün sonra otomatik silinir.</summary>
    public int ComplaintRetentionDays { get; set; } = 365;

    /// <summary>
    /// Devora KVKK şablonu bu kliniğin (düzenlenmemiş) metninde yeni sürüme yükseltildiyse: şablon sürümü ve zamanı.
    /// Yönetici panelde uyarıyı kapatana kadar dolu kalır.
    /// </summary>
    public string? ConsentTemplateUpgradedTo { get; set; }
    public DateTime? ConsentTemplateUpgradedAtUtc { get; set; }
    public DateTime? SuspendedAtUtc { get; set; }
    public string? SuspendReason { get; set; }

    public List<User> Users { get; set; } = new();
}
