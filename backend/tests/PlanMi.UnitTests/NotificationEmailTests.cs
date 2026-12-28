using System.Net.Sockets;
using MailKit.Net.Smtp;
using MailKit.Security;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Booking;
using PlanMi.Application.Emails;
using PlanMi.Domain.Common;
using PlanMi.Domain.Enums;
using PlanMi.Infrastructure.Notifications;

namespace PlanMi.UnitTests;

/// <summary>4.1: gönderici adı / Reply-To, SMTP hata sınıflandırması, hatırlatma ve davet e-postaları.</summary>
public class NotificationEmailTests
{
    private static readonly EmailOptions Options = new() { FromAddress = "gonderici@ornek.example", FromName = "PlanMi" };

    [Fact]
    public void Clinic_mail_shows_clinic_name_but_always_sends_from_the_configured_address_and_replies_to_the_clinic()
    {
        var m = new OutgoingMessage(NotificationChannel.Email, "hasta@example.com", "Ayşe", "Konu", "<p>x</p>", "x")
        { SenderClinicName = "Papatya Diş Kliniği", ReplyTo = "info@papatya.example" };
        var mime = SmtpEmailSender.Compose(Options, m);
        var from = Assert.Single(mime.From.Mailboxes);
        Assert.Equal(("Papatya Diş Kliniği · PlanMi", "gonderici@ornek.example"), (from.Name, from.Address));
        Assert.Equal("info@papatya.example", Assert.Single(mime.ReplyTo.Mailboxes).Address);
    }

    [Fact]
    public void Platform_mail_and_bad_reply_to_fall_back_safely()
    {
        var mime = SmtpEmailSender.Compose(Options,
            new OutgoingMessage(NotificationChannel.Email, "x@example.com", null, "Konu", null, "x") { ReplyTo = "geçersiz adres" });
        Assert.Equal("PlanMi", Assert.Single(mime.From.Mailboxes).Name);
        Assert.Empty(mime.ReplyTo);
        // Klinik adındaki satır sonu tek boşluğa iner (başlık enjeksiyonu yok).
        Assert.Equal("Klinik Bcc: x · PlanMi", SmtpEmailSender.DisplayName("Klinik\r\nBcc: x", "PlanMi"));
        Assert.Equal("PlanMi", SmtpEmailSender.DisplayName("   ", "PlanMi"));
    }

    [Theory]
    [InlineData(SmtpStatusCode.ServiceNotAvailable, true, "smtp.421")]      // geçici ret / kota
    [InlineData(SmtpStatusCode.InsufficientStorage, true, "smtp.452")]
    [InlineData(SmtpStatusCode.MailboxUnavailable, false, "smtp.550")]     // kalıcı: alıcı yok
    [InlineData(SmtpStatusCode.TransactionFailed, false, "smtp.554")]
    public void Smtp_replies_are_classified_by_status_code(SmtpStatusCode status, bool transient, string code)
    {
        var e = SmtpEmailSender.Classify(new SmtpCommandException(SmtpErrorCode.RecipientNotAccepted, status, "alici@example.com reddedildi"));
        Assert.Equal((transient, code), (e.Transient, e.Code));
        Assert.DoesNotContain("@", e.Message); // hata kodu kişisel veri içermez
    }

    [Fact]
    public void Connection_and_auth_failures_are_transient()
    {
        Assert.True(SmtpEmailSender.Classify(new SocketException()).Transient);
        Assert.Equal("smtp.auth", SmtpEmailSender.Classify(new AuthenticationException("bad")).Code);
        Assert.True(SmtpEmailSender.Classify(new AuthenticationException("bad")).Transient);
    }

    private static PatientAppointmentDto Appt(bool canChange, Language lang = Language.Tr) => new("demo", "Papatya", "0216 555 01 23", "Moda Cd. 1",
        "Europe/Istanbul", Guid.NewGuid(), new LocalizedText { Tr = "Muayene", En = "Examination" }, Guid.NewGuid(), "Dt. Elif Kaya",
        new DateTime(2027, 1, 4, 7, 0, 0, DateTimeKind.Utc), new DateTime(2027, 1, 4, 7, 30, 0, DateTimeKind.Utc), AppointmentStatus.Confirmed,
        canChange, new DateTime(2027, 1, 3, 7, 0, 0, DateTimeKind.Utc), lang);

    [Fact]
    public void Reminder_links_only_while_changes_are_allowed()
    {
        var open = BookingEmails.Reminder("h@example.com", "Ayşe", Appt(canChange: true), "http://web/randevu#t=abc", soon: false);
        Assert.Equal("Randevu hatırlatması – Papatya, 04.01.2027 10:00", open.Subject);
        Assert.Contains("#t=abc", open.TextBody);
        var locked = BookingEmails.Reminder("h@example.com", "Ayşe", Appt(canChange: false), "http://web/randevu#t=abc", soon: true);
        Assert.DoesNotContain("#t=", locked.TextBody);
        Assert.Contains("kliniği arayın", locked.TextBody);
        var en = BookingEmails.Reminder("h@example.com", "Jane", Appt(canChange: true, Language.En), null, soon: true);
        Assert.Equal("Appointment reminder – Papatya, 04/01/2027 10:00", en.Subject);
    }

    [Fact]
    public void Patient_mail_is_headed_by_the_clinic_and_platform_mail_by_PlanMi()
    {
        PatientAppointmentDto a = Appt(canChange: true) with { ClinicName = "Diş & Gülüş" };
        OutgoingMessage[] patient =
        [
            BookingEmails.VerificationCode("h@example.com", a.ClinicName, "123456", Language.Tr, 10),
            BookingEmails.Booked("h@example.com", "Ayşe", a, "http://web/randevu#t=abc"),
            BookingEmails.Survey("h@example.com", "Ayşe", a, "http://web/anket#t=abc"),
            BookingEmails.Checkup("h@example.com", "Ayşe", Language.Tr, a.ClinicName, null, null, "http://web/hatirlatma-iptal#t=abc"),
            PrivacyEmails.Received("h@example.com", a.ClinicName, Language.Tr),
        ];
        Assert.All(patient, m =>
        {
            var html = m.HtmlBody!;
            var title = html.IndexOf($">{System.Net.WebUtility.HtmlEncode("Diş & Gülüş")}</div>", StringComparison.Ordinal);
            Assert.InRange(title, 0, html.IndexOf("<p>", StringComparison.Ordinal)); // klinik adı (kaçırılmış) gövdeden önce
            Assert.True(html.IndexOf(">PlanMi</div>", StringComparison.Ordinal) > html.IndexOf(EmailTemplates.FooterMarker, StringComparison.Ordinal)); // PlanMi en altta
        });
        var platform = EmailTemplates.PasswordReset("p@example.com", "Personel", "http://web/x", Language.Tr, isInvitation: false).HtmlBody!;
        Assert.InRange(platform.IndexOf(">PlanMi</div>", StringComparison.Ordinal), 0, platform.IndexOf("<p>", StringComparison.Ordinal));
    }

    [Fact]
    public void Invitations_offer_booking_link_or_phone_and_an_opt_out_note()
    {
        var withLink = BookingEmails.NextSession("h@example.com", "Ayşe", Language.Tr, "Papatya", "0216", "Kanal tedavisi", 2, 3,
            new DateOnly(2027, 1, 11), "http://web/klinik/demo/randevu?tedavi=1");
        Assert.Contains("Kanal tedavisi tedavinizin 2/3. seansı 11.01.2027", withLink.TextBody);
        Assert.Contains("http://web/klinik/demo/randevu?tedavi=1", withLink.TextBody);
        Assert.Contains("yanıtlayarak", withLink.TextBody); // sonraki seans: tedaviye bağlı, yanıtla notu
        var checkup = BookingEmails.Checkup("h@example.com", "Jane", Language.En, "Papatya", "0216", null, "http://web/hatirlatma-iptal?lang=en#t=abc");
        Assert.Equal("Time for your check-up – Papatya", checkup.Subject);
        Assert.Contains("0216", checkup.TextBody);
        // Kontrol hatırlatması: "yanıtla" değil, tek tıkla bağlantı.
        Assert.DoesNotContain("reply to this email", checkup.TextBody);
        Assert.Contains("I do not want these reminders: http://web/hatirlatma-iptal?lang=en#t=abc", checkup.TextBody);
        Assert.Contains("href=\"http://web/hatirlatma-iptal?lang=en#t=abc\"", checkup.HtmlBody);
    }
}
