using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using PlanMi.Application.Abstractions;
using PlanMi.Domain.Enums;

namespace PlanMi.Infrastructure.Notifications;

public sealed class EmailOptions
{
    public string Provider { get; set; } = "Smtp";
    public string FromAddress { get; set; } = "no-reply@planmi.local";
    public string FromName { get; set; } = "PlanMi";
    public SmtpOptions Smtp { get; set; } = new();

    public sealed class SmtpOptions
    {
        public string Host { get; set; } = "localhost";
        public int Port { get; set; } = 1025;
        public bool UseStartTls { get; set; }
        public string? Username { get; set; }
        public string? Password { get; set; }
    }
}

/// <summary>
/// Başlangıç doğrulaması: SMTP kullanıcı adı verilmişse şifre de zorunludur (eksikse uygulama anlaşılır bir hatayla
/// açılmaz). Kullanıcı adı boşsa kimlik doğrulama yapılmaz (Mailpit gibi yerel sunucular).
/// </summary>
public sealed class EmailOptionsValidator : IValidateOptions<EmailOptions>
{
    public ValidateOptionsResult Validate(string? name, EmailOptions o)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(o.Smtp.Host))
            errors.Add("Email__Smtp__Host ayarlanmamış.");
        if (o.Smtp.Port is < 1 or > 65535)
            errors.Add("Email__Smtp__Port 1–65535 arasında olmalı.");
        if (!string.IsNullOrWhiteSpace(o.Smtp.Username) && string.IsNullOrEmpty(o.Smtp.Password))
            errors.Add("Email__Smtp__Username verilmiş ama Email__Smtp__Password boş. SMTP kimlik doğrulaması için şifreyi " +
                       "ortam değişkeni olarak verin; kimlik doğrulama istemeyen sunucularda (ör. Mailpit) kullanıcı adını boş bırakın.");
        if (string.IsNullOrWhiteSpace(o.FromAddress))
            errors.Add("Email__FromAddress ayarlanmamış.");
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}

/// <summary>
/// SMTP ile e-posta (MailKit). Brevo, Azure Communication Services SMTP, Mailpit veya herhangi bir
/// SMTP sunucusuyla yalnızca ortam değişkenleri değiştirilerek çalışır.
/// </summary>
public sealed class SmtpEmailSender(IOptions<EmailOptions> options) : INotificationSender
{
    public NotificationChannel Channel => NotificationChannel.Email;

    public async Task SendAsync(OutgoingMessage message, CancellationToken ct = default)
    {
        var o = options.Value;
        var mime = Compose(o, message);
        try { await DeliverAsync(o, mime, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { throw Classify(ex); }
    }

    /// <summary>
    /// MIME mesajı: adres her zaman <c>Email__FromAddress</c> (Brevo'da doğrulanmış gönderici), görünen ad klinikle birlikte,
    /// Reply-To kliniğin e-postası (geçersizse eklenmez).
    /// </summary>
    public static MimeMessage Compose(EmailOptions o, OutgoingMessage message)
    {
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(DisplayName(message.SenderClinicName, o.FromName), o.FromAddress));
        mime.To.Add(new MailboxAddress(message.RecipientName ?? "", message.Recipient));
        if (!string.IsNullOrWhiteSpace(message.ReplyTo) && MailboxAddress.TryParse(message.ReplyTo, out var replyTo))
            mime.ReplyTo.Add(replyTo);
        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder { HtmlBody = message.HtmlBody, TextBody = message.TextBody }.ToMessageBody();
        return mime;
    }

    /// <summary>Görünen gönderici: "Papatya Diş Kliniği · PlanMi"; klinik adı yoksa yalnızca <c>Email__FromName</c>.</summary>
    public static string DisplayName(string? clinicName, string fromName)
    {
        var clinic = string.Join(' ', (clinicName ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)); // satır sonu/boşluk temizliği
        return clinic.Length == 0 ? fromName : $"{clinic} · {fromName}";
    }

    /// <summary>
    /// Geçici: bağlantı/zaman aşımı/protokol hatası, kimlik doğrulama (yanlış ayar düzeltilince geçer) ve 4xx yanıtlar (ör. günlük kota,
    /// geçici ret). Kalıcı: 5xx alıcı/mesaj reddi. Mesaja yalnızca tür ve SMTP durum kodu yazılır (alıcı adresi değil).
    /// </summary>
    public static NotificationDeliveryException Classify(Exception ex) => ex switch
    {
        NotificationDeliveryException d => d,
        SmtpCommandException c => new NotificationDeliveryException((int)c.StatusCode < 500, $"smtp.{(int)c.StatusCode}", ex),
        AuthenticationException => new NotificationDeliveryException(true, "smtp.auth", ex),
        _ => new NotificationDeliveryException(true, $"smtp.{ex.GetType().Name}", ex),
    };

    private static async Task DeliverAsync(EmailOptions o, MimeMessage mime, CancellationToken ct)
    {
        using var client = new SmtpClient();
        await client.ConnectAsync(o.Smtp.Host, o.Smtp.Port,
            o.Smtp.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto, ct);
        if (!string.IsNullOrWhiteSpace(o.Smtp.Username))
        {
            // EmailOptionsValidator başlangıçta şifreyi zorunlu kılar; burası yalnızca ek güvence.
            var password = o.Smtp.Password
                ?? throw new InvalidOperationException("Email__Smtp__Password ayarlanmamış.");
            await client.AuthenticateAsync(o.Smtp.Username, password, ct);
        }
        await client.SendAsync(mime, ct);
        await client.DisconnectAsync(true, ct);
    }
}
