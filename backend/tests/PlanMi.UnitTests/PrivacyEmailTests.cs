using PlanMi.Application.Abstractions;
using PlanMi.Application.Emails;
using PlanMi.Application.Privacy;
using PlanMi.Domain.Enums;

namespace PlanMi.UnitTests;

/// <summary>4.3: silme talebi e-postaları ve her hasta e-postasının altındaki silme bağlantısı.</summary>
public class PrivacyEmailTests
{
    private static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    [Fact]
    public void Footer_link_goes_where_the_layout_marker_is_and_at_the_end_of_the_text()
    {
        var m = new OutgoingMessage(NotificationChannel.Email, "h@example.com", "Hasta", "Konu", EmailTemplates.Layout("<p>Gövde</p>"), "Gövde");
        var tr = PrivacyEmails.WithDataRequestLink(m, "https://web.test/veri-silme#t=abc", Language.Tr);
        Assert.DoesNotContain(EmailTemplates.FooterMarker, tr.HtmlBody);
        Assert.Contains("Verilerimin silinmesini istiyorum", tr.HtmlBody);
        Assert.True(tr.HtmlBody!.IndexOf("Gövde", StringComparison.Ordinal) < tr.HtmlBody.IndexOf("veri-silme", StringComparison.Ordinal));
        Assert.EndsWith("https://web.test/veri-silme#t=abc", tr.TextBody);
        Assert.Contains("I want my data deleted", PrivacyEmails.WithDataRequestLink(m, "https://x/veri-silme?lang=en#t=a", Language.En).HtmlBody);
    }

    [Fact]
    public void Result_emails_state_cancellations_backup_period_and_rejection_reason_in_the_patients_language()
    {
        var done = PrivacyEmails.Completed("h@example.com", "Papatya", 2, Language.Tr);
        Assert.Contains("ileri tarihli 2 randevunuz iptal edildi", done.TextBody);
        Assert.Contains($"en geç {DataRetention.BackupRetentionDays} gün", done.TextBody);
        var en = PrivacyEmails.Completed("h@example.com", "Papatya", 0, Language.En);
        Assert.Contains("no future appointments", en.TextBody);
        Assert.Contains($"within {DataRetention.BackupRetentionDays} days", en.TextBody);

        var rej = PrivacyEmails.Rejected("h@example.com", "Papatya", "0216 000 00 00", "Yasal saklama yükümlülüğü <b>", Language.Tr);
        Assert.Contains("Yasal saklama yükümlülüğü <b>", rej.TextBody);
        Assert.Contains("&lt;b&gt;", rej.HtmlBody); // gerekçe HTML'de kaçışlı
        Assert.DoesNotContain("<b>", rej.HtmlBody);
        Assert.Contains("0216 000 00 00", rej.TextBody);
    }

    [Fact]
    public void Staff_reminders_carry_only_clinic_dates_and_panel_link()
    {
        var at = new DateTime(2026, 12, 1, 21, 30, 0, DateTimeKind.Utc); // İstanbul'da 2 Aralık
        var r = PrivacyEmails.AdminReminder("a@example.com", "Yönetici", "Papatya", [at], Istanbul, "https://web.test/panel/data-requests", Language.Tr);
        Assert.Contains("02.12.2026", r.TextBody);
        Assert.Contains("https://web.test/panel/data-requests", r.TextBody);
        var s = PrivacyEmails.SuperAdminNotice("s@example.com", "Süper", "Papatya", [at, at], Istanbul);
        Assert.Contains("2 veri silme talebi 20 gündür", s.TextBody);
    }
}
