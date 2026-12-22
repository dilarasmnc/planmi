namespace PlanMi.Domain.Enums;

public enum UserRole { SuperAdmin = 1, ClinicAdmin = 2, Dentist = 3, Receptionist = 4 }

public enum ClinicStatus { Active = 1, Suspended = 2 }

/// <summary>Faz 1'de yalnızca Dental. İleride başka klinik türleri eklenebilir.</summary>
public enum ClinicType { Dental = 1 }

public enum Language { Tr = 1, En = 2 }

public enum TimeOffType { Leave = 1, Holiday = 2, Other = 3 }

public enum ReservedBlockType { Emergency = 1 }

public enum AppointmentStatus { Pending = 1, Confirmed = 2, Cancelled = 3, NoShow = 4, Completed = 5 }

/// <summary>Randevunun nereden geldiği (raporlar için).</summary>
public enum AppointmentSource { Online = 1, Phone = 2, WalkIn = 3, Staff = 4 }

public enum AppointmentChange { Created = 1, Rescheduled = 2, StatusChanged = 3, Updated = 4 }

/// <summary>KVKK onayının nasıl alındığı.</summary>
public enum ConsentChannel { Online = 1, Staff = 2 }

/// <summary>KVKK metin türü: aydınlatma metni (bilgilendirme) ve açık rıza metni.</summary>
public enum ConsentTextKind { InformationNotice = 1, ExplicitConsent = 2 }

/// <summary>
/// Ayrı ayrı kaydedilen onaylar: aydınlatma metninin okunması (zorunlu bilgilendirme, rıza değil), şikâyet/sağlık
/// verisi için açık rıza (isteğe bağlı) ve şikâyetin yurt dışındaki AI hizmetine aktarımı için açık rıza (isteğe bağlı).
/// <c>CheckupReminder</c>: 6 aylık kontrol hatırlatması e-postası için önceden onay (ticari elektronik ileti sayılabilir; 4.1).
/// Hastanın güncel tercihi en son kaydıdır: işaretlenince Granted=true, e-postadaki "istemiyorum" bağlantısıyla Granted=false.
/// </summary>
public enum ConsentKind { InformationNoticeAcknowledged = 1, ExplicitConsent = 2, AiTransfer = 3, CheckupReminder = 4 }

/// <summary>Hasta erişim bağlantısının tek amacı. Unsubscribe: kontrol hatırlatmalarını tek tıkla durdurma (4.1).</summary>
public enum AccessTokenPurpose { Manage = 1, Survey = 2, Unsubscribe = 3, DataRequest = 4 }

/// <summary>Silme talebi durumu (4.3). Onay ile anonimleştirme aynı işlemde: <c>Approved</c> ara durum, kayıtta <c>Completed</c>.</summary>
public enum DataRequestStatus { Received = 1, Approved = 2, Rejected = 3, Completed = 4 }

public enum JobTrigger { Schedule = 1, Manual = 2 }

public enum TreatmentSeriesStatus { Active = 1, Cancelled = 2 }

/// <summary>Tanıtım sayfası bölümleri; yönetici görünürlük ve sırayı belirler.</summary>
public enum PageSectionKey { About = 1, Treatments = 2, Dentists = 3, Gallery = 4, Faq = 5, OpeningHours = 6, Contact = 7 }

public enum SocialPlatform { Website = 1, Instagram = 2, Facebook = 3, X = 4, YouTube = 5, LinkedIn = 6, TikTok = 7 }

/// <summary>AI içerik asistanının taslak üretebildiği alanlar (3.7).</summary>
public enum ContentTarget { Tagline = 1, About = 2, SeoTitle = 3, SeoDescription = 4, TreatmentDescription = 5, DentistBio = 6, Faq = 7 }

public enum AiDraftStatus { Pending = 1, Applied = 2, Discarded = 3 }

public enum NotificationChannel { Email = 1, Sms = 2 }

/// <summary>Bildirim türü (4.1). İptalin hastadan mı klinikten mi geldiği metni değiştirir.</summary>
public enum NotificationKind
{
    AppointmentBooked = 1,
    AppointmentConfirmed = 2,
    AppointmentRescheduled = 3,
    AppointmentCancelledByPatient = 4,
    AppointmentCancelledByClinic = 5,
    Reminder24h = 6,
    Reminder2h = 7,
    NextSessionReminder = 8,
    CheckupReminder = 9,
    /// <summary>Randevu "Geldi" olunca 3 saat sonra (gece 21:00–10:00 arasına düşerse 10:00'da) iç memnuniyet anketi (4.2).</summary>
    SatisfactionSurvey = 10,
    /// <summary>Silme talebi (4.3): alındı / tamamlandı / reddedildi. Alıcı satırdadır (hasta anonimleşse de gider).</summary>
    DataRequestReceived = 11,
    DataRequestCompleted = 12,
    DataRequestRejected = 13,
}

/// <summary>Skipped: gönderim anında artık geçerli değil (randevu iptal/taşındı, hasta anonimleştirildi, klinik askıda).</summary>
public enum NotificationStatus { Pending = 1, Processing = 2, Sent = 3, Failed = 4, Skipped = 5 }
