using System.Net;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Privacy;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Emails;

/// <summary>
/// KVKK silme talebi e-postaları (4.3): hastaya alındı / tamamlandı / reddedildi; yöneticiye 7. gün hatırlatması; süper admine 20. gün
/// bildirimi. Personel e-postalarında hasta adı/iletişim bilgisi yok (yalnızca klinik, talep tarihi, gün sayısı).
/// </summary>
public static class PrivacyEmails
{
    private static string E(string s) => WebUtility.HtmlEncode(s);
    private static string Day(DateTime utc, TimeZoneInfo tz, Language lang) =>
        TimeZoneInfo.ConvertTimeFromUtc(utc, tz).ToString(lang == Language.Tr ? "dd.MM.yyyy" : "dd/MM/yyyy");

    private static OutgoingMessage Build(string to, string? name, string subject, IEnumerable<string> paragraphs, string? link = null,
        string? button = null, string? clinicName = null)
    {
        var ps = paragraphs.ToList();
        var html = EmailTemplates.Layout(string.Concat(ps.Select(p => $"<p>{E(p)}</p>"))
            + (link is null ? "" : $"""<p><a href="{E(link)}" style="background:#5B4FD1;color:#fff;padding:12px 20px;border-radius:8px;text-decoration:none;display:inline-block">{E(button!)}</a></p>"""), clinicName);
        var text = string.Join("\n\n", ps) + (link is null ? "" : $"\n\n{button}: {link}");
        return new OutgoingMessage(NotificationChannel.Email, to, name, subject, html, text);
    }

    /// <summary>Hastaya giden e-posta: üstte klinik adı. Personel ve süper admin e-postaları platform başlığıyla kalır.</summary>
    private static OutgoingMessage ForPatient(string to, string clinicName, string subject, IEnumerable<string> paragraphs) =>
        Build(to, null, subject, paragraphs, clinicName: clinicName);

    /// <summary>Hasta e-postasının altına silme talebi bağlantısı ekler (Layout'taki işaretin yerine; metin sürümünün sonuna).</summary>
    public static OutgoingMessage WithDataRequestLink(OutgoingMessage m, string link, Language lang)
    {
        var note = lang == Language.Tr ? "Kişisel verilerinizin silinmesini istiyorsanız:" : "If you want your personal data to be deleted:";
        var label = lang == Language.Tr ? "Verilerimin silinmesini istiyorum" : "I want my data deleted";
        var html = m.HtmlBody?.Replace(EmailTemplates.FooterMarker,
            $"""<p style="color:#6b6b7b;font-size:12px;margin-top:24px;border-top:1px solid #eee;padding-top:12px">{E(note)} <a href="{E(link)}" style="color:#5B4FD1">{E(label)}</a></p>""");
        return m with { HtmlBody = html, TextBody = $"{m.TextBody}\n\n—\n{note} {link}" };
    }

    public static OutgoingMessage Received(string to, string clinicName, Language lang) => lang == Language.Tr
        ? ForPatient(to, clinicName, $"Veri silme talebiniz alındı – {clinicName}", [
            "Merhaba,",
            $"{clinicName} kliniğindeki kişisel verilerinizin silinmesi talebiniz alındı. Talebiniz klinik tarafından değerlendirilecek ve en geç 30 gün içinde sonucu size e-postayla bildirilecektir.",
            "Talebiniz onaylanırsa kimlik ve iletişim bilgileriniz silinir, ileri tarihli randevularınız iptal edilir; randevu istatistikleri kimliğiniz olmadan kalabilir.",
        ])
        : ForPatient(to, clinicName, $"Your data deletion request has been received – {clinicName}", [
            "Hello,",
            $"Your request to delete your personal data at {clinicName} has been received. The clinic will review it and tell you the outcome by email within 30 days at the latest.",
            "If it is approved, your identity and contact details are deleted and your future appointments are cancelled; appointment statistics may be kept without your identity.",
        ]);

    public static OutgoingMessage Completed(string to, string clinicName, int cancelledAppointments, Language lang)
    {
        var days = DataRetention.BackupRetentionDays;
        return lang == Language.Tr
            ? ForPatient(to, clinicName, $"Veri silme talebiniz tamamlandı – {clinicName}", [
                "Merhaba,",
                $"{clinicName} kliniğindeki kişisel verilerinizin silinmesi talebiniz onaylandı ve tamamlandı. Kimlik ve iletişim bilgileriniz, şikâyet açıklamalarınız, randevu notları ve anket yorumlarınız silindi; randevu istatistikleri kimliğiniz olmadan kalır.",
                cancelledAppointments > 0
                    ? $"Bu talep nedeniyle ileri tarihli {cancelledAppointments} randevunuz iptal edildi. Yeniden randevu almak isterseniz klinikle iletişime geçebilirsiniz."
                    : "İleri tarihli randevunuz yoktu.",
                $"Silinen veriler sistem yedeklerinden de en geç {days} gün içinde kendiliğinden kalkar. Daha önce aldığınız e-postalardaki bağlantılar artık çalışmaz.",
            ])
            : ForPatient(to, clinicName, $"Your data deletion request has been completed – {clinicName}", [
                "Hello,",
                $"Your request to delete your personal data at {clinicName} has been approved and completed. Your identity and contact details, complaint descriptions, appointment notes and survey comments have been deleted; appointment statistics are kept without your identity.",
                cancelledAppointments > 0
                    ? $"Because of this request, {cancelledAppointments} future appointment(s) of yours were cancelled. Please contact the clinic if you would like to book again."
                    : "You had no future appointments.",
                $"Deleted data also disappear from system backups within {days} days at the latest. Links in earlier emails no longer work.",
            ]);
    }

    public static OutgoingMessage Rejected(string to, string clinicName, string? clinicPhone, string reason, Language lang)
    {
        var contact = clinicPhone is null ? "" : (lang == Language.Tr ? $" Telefon: {clinicPhone}." : $" Phone: {clinicPhone}.");
        return lang == Language.Tr
            ? ForPatient(to, clinicName, $"Veri silme talebiniz hakkında – {clinicName}", [
                "Merhaba,",
                $"{clinicName} kliniği kişisel verilerinizin silinmesi talebinizi şu gerekçeyle reddetti:",
                reason,
                $"Sorularınız için klinikle iletişime geçebilirsiniz.{contact} KVKK kapsamındaki haklarınız saklıdır; Kişisel Verileri Koruma Kurulu'na şikâyette bulunabilirsiniz.",
            ])
            : ForPatient(to, clinicName, $"About your data deletion request – {clinicName}", [
                "Hello,",
                $"{clinicName} has declined your request to delete your personal data for the following reason:",
                reason,
                $"Please contact the clinic if you have any questions.{contact} Your rights under the Turkish data protection law (KVKK) remain; you may complain to the Personal Data Protection Board.",
            ]);
    }

    /// <summary>7. gün: kliniğin yöneticilerine (hasta adı yok).</summary>
    public static OutgoingMessage AdminReminder(string to, string name, string clinicName, IReadOnlyList<DateTime> requestedAtUtc, TimeZoneInfo tz,
        string panelLink, Language lang)
    {
        var dates = string.Join(", ", requestedAtUtc.Select(d => Day(d, tz, lang)));
        return lang == Language.Tr
            ? Build(to, name, $"Bekleyen veri silme talebi – {clinicName}", [
                $"Merhaba {name},",
                $"{clinicName} için {requestedAtUtc.Count} veri silme talebi en az {DataRetention.RequestAdminReminderDays} gündür karar bekliyor (talep tarihi: {dates}).",
                "KVKK uyarınca talepler en geç 30 gün içinde sonuçlandırılmalıdır. Lütfen panelde onaylayın veya gerekçesiyle reddedin; otomatik silme yapılmaz.",
            ], panelLink, "Talepleri aç")
            : Build(to, name, $"Pending data deletion request – {clinicName}", [
                $"Hello {name},",
                $"{requestedAtUtc.Count} data deletion request(s) for {clinicName} have been waiting for a decision for at least {DataRetention.RequestAdminReminderDays} days (requested on: {dates}).",
                "Under KVKK, requests must be answered within 30 days. Please approve or decline them with a reason in the panel; nothing is deleted automatically.",
            ], panelLink, "Open requests");
    }

    /// <summary>20. gün: süper adminlere (klinik adı ve tarih; hasta bilgisi yok).</summary>
    public static OutgoingMessage SuperAdminNotice(string to, string name, string clinicName, IReadOnlyList<DateTime> requestedAtUtc, TimeZoneInfo tz) =>
        Build(to, name, $"PlanMi: yanıtlanmayan veri silme talebi – {clinicName}", [
            $"Merhaba {name},",
            $"{clinicName} kliniğinde {requestedAtUtc.Count} veri silme talebi {DataRetention.RequestSuperAdminNoticeDays} gündür yanıtlanmadı (talep tarihi: {string.Join(", ", requestedAtUtc.Select(d => Day(d, tz, Language.Tr)))}).",
            "KVKK 30 günlük yanıt süresi dolmak üzere. Klinik yöneticisiyle iletişime geçin. Otomatik silme yapılmaz.",
        ]);
}
