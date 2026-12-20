using PlanMi.Domain.Enums;

namespace PlanMi.Application.Abstractions;

/// <summary>Kanal bağımsız mesaj. E-posta için Subject/HtmlBody, SMS için TextBody kullanılır.</summary>
public sealed record OutgoingMessage(
    NotificationChannel Channel,
    string Recipient,
    string? RecipientName,
    string Subject,
    string? HtmlBody,
    string TextBody)
{
    /// <summary>
    /// Kliniğe ait mesajda kliniğin adı: görünen gönderici "{Klinik} · {Email__FromName}" olur (adres her zaman
    /// <c>Email__FromAddress</c>). Platform e-postalarında (davet, şifre sıfırlama) boş.
    /// </summary>
    public string? SenderClinicName { get; init; }
    /// <summary>Yanıt adresi (kliniğin e-postası): hasta yanıtlarsa doğrudan kliniğe ulaşır.</summary>
    public string? ReplyTo { get; init; }
}

/// <summary>
/// Gönderim hatası. <see cref="Transient"/>: sağlayıcıya ulaşılamadı, geçici ret (4xx), günlük kota, kimlik doğrulama
/// vb. — kuyruk deneme saymadan bekletip yeniden dener. Değilse kalıcı ret (ör. geçersiz alıcı): deneme sayılır.
/// Mesaj kişisel veri içermez (yalnızca tür/durum kodu).
/// </summary>
public sealed class NotificationDeliveryException(bool transient, string code, Exception? inner = null)
    : Exception(code, inner)
{
    public bool Transient { get; } = transient;
    public string Code { get; } = code;
}

/// <summary>
/// E-posta/SMS gönderimi. Uygulama yalnızca bu arayüzü bilir; SMTP (Brevo), ACS, SMS sağlayıcısı
/// gibi ayrıntılar Infrastructure implementasyonlarında kalır.
/// </summary>
public interface INotificationSender
{
    NotificationChannel Channel { get; }
    Task SendAsync(OutgoingMessage message, CancellationToken ct = default);
}
