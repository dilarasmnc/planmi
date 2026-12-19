using System.Globalization;
using System.Net;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Booking;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Emails;

/// <summary>
/// Hasta e-postaları (hastanın dilinde, TR/EN). Saat klinik saat diliminde, tarayıcıdan bağımsız biçimde
/// (TR GG.AA.YYYY, EN DD/MM/YYYY, 24 saat). Şikâyet metni e-postaya asla yazılmaz.
/// </summary>
public static class BookingEmails
{
    public static OutgoingMessage VerificationCode(string to, string clinicName, string code, Language lang, int validMinutes)
    {
        var tr = lang == Language.Tr;
        var subject = tr ? "Randevu doğrulama kodunuz" : "Your appointment verification code"; // kod konu satırında yok (kilit ekranı bildirimi)
        var intro = tr
            ? $"{clinicName} için online randevunuzu tamamlamak üzere doğrulama kodunuz aşağıdadır. Kod {validMinutes} dakika geçerlidir."
            : $"Here is your verification code to complete your online appointment with {clinicName}. The code is valid for {validMinutes} minutes.";
        var ignore = tr
            ? "Bu isteği siz yapmadıysanız bu e-postayı yok sayabilirsiniz; randevu oluşturulmaz."
            : "If you did not request this, you can ignore this email; no appointment will be created.";
        var html = EmailTemplates.Layout($"""
            <p>{E(intro)}</p>
            <p style="font-size:32px;letter-spacing:8px;font-weight:700;color:#5B4FD1;margin:16px 0">{E(code)}</p>
            <p style="color:#6b6b7b;font-size:14px">{E(ignore)}</p>
            """);
        return new OutgoingMessage(NotificationChannel.Email, to, null, subject, html, $"{intro}\n\n{code}\n\n{ignore}");
    }

    public static OutgoingMessage Booked(string to, string name, PatientAppointmentDto a, string manageLink)
    {
        var tr = a.Language == Language.Tr;
        var pending = a.Status == AppointmentStatus.Pending;
        var subject = pending
            ? (tr ? $"Randevu talebiniz alındı – {a.ClinicName}" : $"Appointment request received – {a.ClinicName}")
            : (tr ? $"Randevunuz onaylandı – {a.ClinicName}" : $"Your appointment is confirmed – {a.ClinicName}");
        var intro = pending
            ? (tr ? "Randevu talebiniz alındı. Klinik onayladığında size ayrıca e-posta gönderilecek." : "We have received your appointment request. You will receive another email when the clinic confirms it.")
            : (tr ? "Randevunuz oluşturuldu ve onaylandı." : "Your appointment has been booked and confirmed.");
        return Build(to, name, a, subject, intro, manageLink);
    }

    public static OutgoingMessage Rescheduled(string to, string name, PatientAppointmentDto a, string manageLink)
    {
        var tr = a.Language == Language.Tr;
        var subject = tr ? $"Randevunuz değiştirildi – {a.ClinicName}" : $"Your appointment has been changed – {a.ClinicName}";
        var intro = a.Status == AppointmentStatus.Pending
            ? (tr ? "Randevunuzun yeni saati kaydedildi; klinik onayladığında size ayrıca e-posta gönderilecek." : "The new time of your appointment has been saved; you will receive another email when the clinic confirms it.")
            : (tr ? "Randevunuzun yeni saati aşağıdadır." : "Here is the new time of your appointment.");
        return Build(to, name, a, subject, intro, manageLink);
    }

    public static OutgoingMessage Cancelled(string to, string name, PatientAppointmentDto a)
    {
        var tr = a.Language == Language.Tr;
        var subject = tr ? $"Randevunuz iptal edildi – {a.ClinicName}" : $"Your appointment has been cancelled – {a.ClinicName}";
        var intro = tr ? "Aşağıdaki randevunuz isteğiniz üzerine iptal edildi." : "The appointment below has been cancelled at your request.";
        return Build(to, name, a, subject, intro, null);
    }

    private static OutgoingMessage Build(string to, string name, PatientAppointmentDto a, string subject, string intro, string? manageLink)
    {
        var tr = a.Language == Language.Tr;
        var hello = tr ? $"Merhaba {name}," : $"Hello {name},";
        var rows = new List<(string Label, string Value)>
        {
            (tr ? "Klinik" : "Clinic", a.ClinicName),
            (tr ? "Tarih ve saat" : "Date and time", When(a)),
            (tr ? "Tedavi" : "Treatment", a.Treatment.Get(a.Language) ?? ""),
            (tr ? "Hekim" : "Dentist", a.DentistName),
        };
        if (a.ClinicAddress is { } addr) rows.Add((tr ? "Adres" : "Address", addr));
        if (a.ClinicPhone is { } phone) rows.Add((tr ? "Telefon" : "Phone", phone));

        var deadline = Local(a.ChangeDeadlineUtc, a);
        var manageText = manageLink is null ? null : tr
            ? $"Randevunuzu {deadline} tarihine kadar aşağıdaki bağlantıdan iptal edebilir veya değiştirebilirsiniz. Bağlantı yalnızca bu randevu içindir; kimseyle paylaşmayın."
            : $"You can cancel or change your appointment until {deadline} using the link below. The link is for this appointment only; do not share it.";
        var button = tr ? "Randevumu yönet" : "Manage my appointment";
        var table = string.Concat(rows.Select(r =>
            $"<tr><td style=\"padding:4px 12px 4px 0;color:#6b6b7b\">{E(r.Label)}</td><td style=\"padding:4px 0;font-weight:600\">{E(r.Value)}</td></tr>"));
        var manageHtml = manageLink is null ? "" : $"""
            <p>{E(manageText!)}</p>
            <p><a href="{E(manageLink)}" style="background:#5B4FD1;color:#fff;padding:12px 20px;border-radius:8px;text-decoration:none;display:inline-block">{E(button)}</a></p>
            """;
        var html = EmailTemplates.Layout($"""
            <p>{E(hello)}</p>
            <p>{E(intro)}</p>
            <table style="border-collapse:collapse;margin:12px 0">{table}</table>
            {manageHtml}
            """);
        var text = $"{hello}\n\n{intro}\n\n{string.Join("\n", rows.Select(r => $"{r.Label}: {r.Value}"))}"
                   + (manageLink is null ? "" : $"\n\n{manageText}\n{manageLink}");
        return new OutgoingMessage(NotificationChannel.Email, to, name, subject, html, text);
    }

    /// <summary>Klinik saat diliminde: TR "18.12.2026 14:30", EN "18/12/2026 14:30" (tarayıcıdan bağımsız, 24 saat).</summary>
    public static string Local(DateTime utc, PatientAppointmentDto a)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(a.TimeZoneId);
        var local = TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
        return local.ToString(a.Language == Language.Tr ? "dd.MM.yyyy HH:mm" : "dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
    }

    private static string When(PatientAppointmentDto a)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(a.TimeZoneId);
        var end = TimeZoneInfo.ConvertTimeFromUtc(a.EndUtc, tz);
        return $"{Local(a.StartUtc, a)}–{end.ToString("HH:mm", CultureInfo.InvariantCulture)}";
    }

    private static string E(string s) => WebUtility.HtmlEncode(s);
}
