namespace PlanMi.Application.Abstractions;

public enum NotificationChannel { Email = 1, Sms = 2 }

/// <summary>Kanal bağımsız mesaj. E-posta için Subject/HtmlBody, SMS için TextBody kullanılır.</summary>
public sealed record OutgoingMessage(
    NotificationChannel Channel,
    string Recipient,
    string? RecipientName,
    string Subject,
    string? HtmlBody,
    string TextBody);

/// <summary>
/// E-posta/SMS gönderimi. Uygulama yalnızca bu arayüzü bilir; SMTP (Brevo), ACS, SMS sağlayıcısı
/// gibi ayrıntılar Infrastructure implementasyonlarında kalır.
/// </summary>
public interface INotificationSender
{
    NotificationChannel Channel { get; }
    Task SendAsync(OutgoingMessage message, CancellationToken ct = default);
}
