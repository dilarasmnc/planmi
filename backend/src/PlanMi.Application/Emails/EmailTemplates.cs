using System.Net;
using PlanMi.Application.Abstractions;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Emails;

/// <summary>
/// Hesap e-postaları (TR/EN). Randevu bildirim şablonları 4. aşamada PlanMi.Jobs içine eklenecek.
/// </summary>
public static class EmailTemplates
{
    public static OutgoingMessage PasswordReset(string to, string name, string link, Language lang, bool isInvitation)
    {
        var tr = lang == Language.Tr;
        var subject = isInvitation
            ? (tr ? "PlanMi hesabınız oluşturuldu" : "Your PlanMi account has been created")
            : (tr ? "PlanMi şifre sıfırlama" : "PlanMi password reset");
        var intro = isInvitation
            ? (tr ? "PlanMi'de sizin için bir hesap oluşturuldu. Şifrenizi belirlemek için aşağıdaki bağlantıyı kullanın. Bağlantı 72 saat geçerlidir."
                  : "An account has been created for you on PlanMi. Use the link below to set your password. The link is valid for 72 hours.")
            : (tr ? "Şifrenizi sıfırlamak için aşağıdaki bağlantıyı kullanın. Bağlantı 1 saat geçerlidir. Bu isteği siz yapmadıysanız bu e-postayı yok sayabilirsiniz."
                  : "Use the link below to reset your password. The link is valid for 1 hour. If you did not request this, you can ignore this email.");
        var button = isInvitation ? (tr ? "Şifremi belirle" : "Set my password") : (tr ? "Şifremi sıfırla" : "Reset my password");
        var hello = tr ? $"Merhaba {name}," : $"Hello {name},";

        var html = Layout($"""
            <p>{WebUtility.HtmlEncode(hello)}</p>
            <p>{intro}</p>
            <p><a href="{WebUtility.HtmlEncode(link)}" style="background:#5B4FD1;color:#fff;padding:12px 20px;border-radius:8px;text-decoration:none;display:inline-block">{button}</a></p>
            """);
        var text = $"{hello}\n\n{intro}\n\n{link}";
        return new OutgoingMessage(NotificationChannel.Email, to, name, subject, html, text);
    }

    /// <summary>Hasta e-postalarında "verilerimin silinmesini istiyorum" alt notunun yeri (PrivacyEmails.WithDataRequestLink).</summary>
    public const string FooterMarker = "<!--planmi-footer-->";

    /// <summary>Klinik e-postasında üstte klinik adı, altta küçük "PlanMi"; platform e-postasında (klinik adı yok) üstte PlanMi.</summary>
    public static string Layout(string inner, string? clinicName = null) => $"""
        <div style="font-family:Inter,Arial,sans-serif;background:#F5F3FE;padding:24px;color:#2A2A38">
          <div style="max-width:560px;margin:auto;background:#fff;border-radius:12px;padding:24px">
            {(clinicName is null
                ? "<div style=\"font-family:'Dancing Script',cursive;font-size:28px;color:#8C7CF0;margin-bottom:16px\">PlanMi</div>"
                : $"<div style=\"font-size:22px;line-height:1.3;font-weight:700;color:#2A2A38;margin-bottom:16px;padding-bottom:12px;border-bottom:2px solid #8C7CF0\">{WebUtility.HtmlEncode(clinicName)}</div>")}
            {inner}
            {FooterMarker}
          </div>
          {(clinicName is null ? "" : "<div style=\"font-family:'Dancing Script',cursive;font-size:15px;color:#6b6b7b;text-align:center;margin-top:12px\">PlanMi</div>")}
        </div>
        """;
}
