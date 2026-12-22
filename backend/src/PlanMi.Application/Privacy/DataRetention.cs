namespace PlanMi.Application.Privacy;

/// <summary>
/// KVKK saklama/anonimleştirme sabitleri (4.3; envanter CLAUDE.md → "Kişisel veri envanteri"). Klinik bazındaki süreler
/// <c>Clinic.PatientDataRetentionMonths</c> ve <c>Clinic.ComplaintRetentionDays</c>'te.
/// </summary>
public static class DataRetention
{
    /// <summary>
    /// Veritabanı yedeklerinin en uzun saklama süresi (gün). Azure SQL noktasal geri yükleme (PITR) saklama süresiyle aynı olmalı;
    /// uzun süreli yedek (LTR) kapalı. KVKK metnine <c>{yedek_saklama_gun}</c> olarak girer. Değişirse README → Azure ve şablon sürümü güncellenir.
    /// </summary>
    public const int BackupRetentionDays = 7;

    /// <summary>Saklama süresi dolan hasta, panelde bu kadar gün önceden duyurulur; anonimleştirme ancak duyurudan bu kadar gün sonra yapılır.</summary>
    public const int RetentionNoticeDays = 30;

    /// <summary>Gönderilmiş/başarısız/atlanmış bildirim satırlarındaki alıcı adresi bu kadar gün sonra silinir.</summary>
    public const int NotificationRecipientDays = 30;

    /// <summary>Süresi dolan e-posta doğrulama kodu bu kadar gün sonra silinir.</summary>
    public const int VerificationCodeDays = 1;

    /// <summary>Süresi dolan hasta bağlantı belirteci bu kadar gün sonra silinir.</summary>
    public const int AccessTokenDays = 30;

    /// <summary>Bekleyen silme talebi için yöneticiye hatırlatma (gün) ve süper admine bildirim (gün); KVKK yanıt süresi 30 gün.</summary>
    public const int RequestAdminReminderDays = 7;
    public const int RequestSuperAdminNoticeDays = 20;

    /// <summary>E-postalardaki "verilerimin silinmesini istiyorum" bağlantısının geçerlilik süresi (gün).</summary>
    public const int DataRequestLinkDays = 365;
}
