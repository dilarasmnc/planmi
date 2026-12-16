using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using PlanMi.Application.Abstractions;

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
/// SMTP ile e-posta (MailKit). Brevo, Azure Communication Services SMTP, Mailpit veya herhangi bir
/// SMTP sunucusuyla yalnızca ortam değişkenleri değiştirilerek çalışır.
/// </summary>
public sealed class SmtpEmailSender(IOptions<EmailOptions> options) : INotificationSender
{
    public NotificationChannel Channel => NotificationChannel.Email;

    public async Task SendAsync(OutgoingMessage message, CancellationToken ct = default)
    {
        var o = options.Value;
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(o.FromName, o.FromAddress));
        mime.To.Add(new MailboxAddress(message.RecipientName ?? "", message.Recipient));
        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder { HtmlBody = message.HtmlBody, TextBody = message.TextBody }.ToMessageBody();

        using var client = new SmtpClient();
        await client.ConnectAsync(o.Smtp.Host, o.Smtp.Port,
            o.Smtp.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto, ct);
        if (!string.IsNullOrEmpty(o.Smtp.Username))
            await client.AuthenticateAsync(o.Smtp.Username, o.Smtp.Password, ct);
        await client.SendAsync(mime, ct);
        await client.DisconnectAsync(true, ct);
    }
}
