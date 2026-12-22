using PlanMi.Domain.Common;
using PlanMi.Domain.Enums;

namespace PlanMi.Domain.Entities;

/// <summary>
/// Hasta kaydı kliniğe aittir (klinikler arası paylaşılmaz). Yalnızca gerekli bilgiler: ad, telefon, e-posta.
/// Anonimleştirildiğinde kimlik alanları silinir, randevu istatistikleri korunur.
/// </summary>
public class Patient : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public string FullName { get; set; } = "";
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? NormalizedEmail { get; set; }
    public Language PreferredLanguage { get; set; } = Language.Tr;
    public bool IsAnonymized { get; set; }
    public DateTime? AnonymizedAtUtc { get; set; }
    /// <summary>
    /// Saklama süresi 30 gün içinde dolacağı için panelde duyurulduğu an (gece işi yazar). Anonimleştirme yalnızca süre dolmuş ve
    /// bu duyurunun üzerinden 30 gün geçmişse yapılır; yeni randevu gelirse temizlenir (4.3).
    /// </summary>
    public DateTime? RetentionNoticeAtUtc { get; set; }
}

public class Appointment : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public Guid PatientId { get; set; }
    public Patient? Patient { get; set; }
    public Guid DentistId { get; set; }
    public Dentist? Dentist { get; set; }
    public Guid UnitId { get; set; }
    public Unit? Unit { get; set; }
    public Guid TreatmentTypeId { get; set; }
    public TreatmentType? TreatmentType { get; set; }

    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public AppointmentStatus Status { get; set; } = AppointmentStatus.Confirmed;
    public AppointmentSource Source { get; set; } = AppointmentSource.Staff;
    public bool IsEmergency { get; set; }

    /// <summary>Personel "mesai dışı, yine de kaydet" onayıyla mesai/mola dışına girdi. Takvimde işaretlenir.</summary>
    public bool IsOutsideWorkingHours { get; set; }

    /// <summary>Hastanın şikâyet metni (sağlık verisi). Yalnızca klinik personeli görür; saklama süresi sonunda silinir.</summary>
    public string? ComplaintText { get; set; }

    public string? CancelReason { get; set; }
    public DateTime? CancelledAtUtc { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }

    /// <summary>İyimser eşzamanlılık belirteci (sağlayıcıdan bağımsız; her değişiklikte yenilenir).</summary>
    public Guid Version { get; set; } = Guid.NewGuid();

    public List<AppointmentStatusHistory> History { get; set; } = new();
    public List<AppointmentNote> Notes { get; set; } = new();
    /// <summary>Çok seanslı tedavinin bir seansıysa bağlı seans.</summary>
    public TreatmentSeriesSession? SeriesSession { get; set; }

    public static readonly AppointmentStatus[] ActiveStatuses =
        [AppointmentStatus.Pending, AppointmentStatus.Confirmed, AppointmentStatus.Completed, AppointmentStatus.NoShow];
}

/// <summary>Randevunun değişiklik geçmişi: kim, ne zaman, ne yaptı.</summary>
public class AppointmentStatusHistory : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public Guid AppointmentId { get; set; }
    public AppointmentChange Change { get; set; }
    public AppointmentStatus? FromStatus { get; set; }
    public AppointmentStatus ToStatus { get; set; }
    public DateTime? OldStartUtc { get; set; }
    public DateTime? NewStartUtc { get; set; }
    public Guid? OldDentistId { get; set; }
    public Guid? NewDentistId { get; set; }
    /// <summary>Null: hasta (online/e-posta linki) veya sistem.</summary>
    public Guid? ChangedByUserId { get; set; }
    public bool OutsideWorkingHoursConfirmed { get; set; }
    public string? Reason { get; set; }
}

/// <summary>Personel notu. Yalnızca o kliniğin personeli görür; hastaya veya herkese açık uçlara asla dönmez.</summary>
public class AppointmentNote : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public Guid AppointmentId { get; set; }
    public Guid AuthorUserId { get; set; }
    public string Body { get; set; } = "";
}

/// <summary>
/// KVKK onay kaydı: her randevu girişinde onay türü başına AYRI satır (aydınlatma okundu / açık rıza / AI aktarımı),
/// hastanın gördüğü metin sürümüyle. Verilmeyen isteğe bağlı onay da `Granted=false` ile yazılır (ne sorulduğu
/// kanıtlanır). Silinmez/değiştirilmez.
/// Personel girişinde: "Hastaya aydınlatma metni bildirildi / onay alındı" kutusu → kanal Staff + işaretleyen kullanıcı.
/// Online akışta: kanal Online, IP adresi.
/// </summary>
public class ConsentRecord : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public Guid PatientId { get; set; }
    public Guid? AppointmentId { get; set; }
    public ConsentChannel Channel { get; set; }
    /// <summary>Personel kanalında kutuyu işaretleyen kullanıcı; online kanalda null.</summary>
    public Guid? RecordedByUserId { get; set; }
    public ConsentKind Kind { get; set; }
    public bool Granted { get; set; }
    /// <summary>Gösterilen metin sürümü (ConsentTexts): aydınlatma → InformationNotice, açık rıza ve AI → ExplicitConsent.</summary>
    public Guid ConsentTextId { get; set; }
    public string? IpAddress { get; set; }
}

/// <summary>
/// Kliniğin KVKK metni sürümü (aydınlatma / açık rıza). Değiştirilmez, silinmez: her düzenleme yeni sürümdür;
/// ConsentRecords hastanın gördüğü sürüme bağlanır. Metindeki {klinik_adi} gibi alanlar gösterimde klinik
/// ayarlarından doldurulur (ConsentTemplates). İlk sürüm Devora şablonundan oluşur.
/// </summary>
public class ConsentText : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public ConsentTextKind Kind { get; set; }
    public int Version { get; set; }
    public LocalizedText Body { get; set; } = new();
    /// <summary>Metin Devora şablonunun değiştirilmemiş hâliyse şablon sürümü; klinik düzenlediyse null.</summary>
    public string? TemplateVersion { get; set; }
    /// <summary>Yayınlayan kullanıcı; klinik oluşturulurken otomatik ilk sürümde null.</summary>
    public Guid? PublishedByUserId { get; set; }
}

/// <summary>
/// Online randevu için e-posta doğrulama kodu: 6 hane, yalnızca hash'i saklanır, 10 dk geçerli, en fazla 5 deneme,
/// tek kullanımlık (randevu oluşunca tüketilir). E-posta normalize edilmiş hâliyle tutulur.
/// </summary>
public class EmailVerificationCode : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public string NormalizedEmail { get; set; } = "";
    public string CodeHash { get; set; } = "";
    public DateTime ExpiresAtUtc { get; set; }
    public int FailedAttempts { get; set; }
    public DateTime? ConsumedAtUtc { get; set; }
    public string? IpAddress { get; set; }
}

/// <summary>
/// Hastanın randevusunu e-postadaki bağlantıyla yönetmesi için süreli, tek amaçlı erişim belirteci. Yalnızca hash'i
/// saklanır. Manage: randevuyu görüntüleme/iptal/taşıma (randevu bitene kadar). Survey: 4. aşamada memnuniyet anketi.
/// </summary>
public class AppointmentAccessToken : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public Guid AppointmentId { get; set; }
    public AccessTokenPurpose Purpose { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
}
