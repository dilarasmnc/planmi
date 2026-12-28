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
            """, clinicName);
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

    public static OutgoingMessage Cancelled(string to, string name, PatientAppointmentDto a, bool byClinic = false)
    {
        var tr = a.Language == Language.Tr;
        var subject = tr ? $"Randevunuz iptal edildi – {a.ClinicName}" : $"Your appointment has been cancelled – {a.ClinicName}";
        var intro = byClinic
            ? (tr ? "Aşağıdaki randevunuz klinik tarafından iptal edildi. Yeni bir randevu için kliniği arayabilir veya online randevu alabilirsiniz."
                  : "The appointment below has been cancelled by the clinic. You can call the clinic or book online for a new appointment.")
            : (tr ? "Aşağıdaki randevunuz isteğiniz üzerine iptal edildi." : "The appointment below has been cancelled at your request.");
        return Build(to, name, a, subject, intro, null);
    }

    /// <summary>Onay bekleyen randevuyu klinik onayladı.</summary>
    public static OutgoingMessage Confirmed(string to, string name, PatientAppointmentDto a, string? manageLink)
    {
        var tr = a.Language == Language.Tr;
        var subject = tr ? $"Randevunuz onaylandı – {a.ClinicName}" : $"Your appointment is confirmed – {a.ClinicName}";
        var intro = tr ? "Randevu talebiniz klinik tarafından onaylandı." : "The clinic has confirmed your appointment request.";
        return Build(to, name, a, subject, intro, manageLink);
    }

    /// <summary>
    /// İç memnuniyet anketi daveti (4.2): tek kullanımlık, 7 gün geçerli bağlantı. Yanıtların yalnızca klinik içinde görüldüğü ve
    /// yayınlanmadığı belirtilir. Randevu ayrıntısı (tedavi) yazılmaz; yalnızca klinik, tarih ve hekim.
    /// </summary>
    public static OutgoingMessage Survey(string to, string name, PatientAppointmentDto a, string surveyLink)
    {
        var tr = a.Language == Language.Tr;
        var hello = tr ? $"Merhaba {name}," : $"Hello {name},";
        var subject = tr ? $"Ziyaretiniz nasıldı? – {a.ClinicName}" : $"How was your visit? – {a.ClinicName}";
        var when = Local(a.StartUtc, a);
        var intro = tr
            ? $"{when} tarihli {a.DentistName} ile randevunuz için kısa bir memnuniyet anketi: 1–5 arası bir puan ve isteğe bağlı kısa bir yorum (yaklaşık 1 dakika)."
            : $"A short satisfaction survey about your appointment with {a.DentistName} on {when}: a score from 1 to 5 and an optional short comment (about 1 minute).";
        var privacy = tr
            ? $"Yanıtınız yalnızca {a.ClinicName} tarafından hizmet kalitesini iyileştirmek için görülür, hiçbir yerde yayınlanmaz. Katılım isteğe bağlıdır. Bağlantı {Domain.Entities.SatisfactionSurveyRules.LinkValidDays} gün geçerlidir ve bir kez kullanılabilir."
            : $"Your answer is seen only by {a.ClinicName} to improve its service and is never published. Taking part is optional. The link is valid for {Domain.Entities.SatisfactionSurveyRules.LinkValidDays} days and can be used once.";
        var button = tr ? "Anketi aç" : "Open the survey";
        var html = EmailTemplates.Layout($"""
            <p>{E(hello)}</p>
            <p>{E(intro)}</p>
            <p><a href="{E(surveyLink)}" style="background:#5B4FD1;color:#fff;padding:12px 20px;border-radius:8px;text-decoration:none;display:inline-block">{E(button)}</a></p>
            <p style="color:#6b6b7b;font-size:13px">{E(privacy)}</p>
            """, a.ClinicName);
        var text = $"{hello}\n\n{intro}\n\n{button}: {surveyLink}\n\n{privacy}";
        return new OutgoingMessage(NotificationChannel.Email, to, name, subject, html, text);
    }

    /// <summary>24 saat / 2 saat hatırlatması. Değişiklik süresi geçtiyse bağlantı yerine "kliniği arayın".</summary>
    public static OutgoingMessage Reminder(string to, string name, PatientAppointmentDto a, string? manageLink, bool soon)
    {
        var tr = a.Language == Language.Tr;
        var when = Local(a.StartUtc, a);
        var subject = tr ? $"Randevu hatırlatması – {a.ClinicName}, {when}" : $"Appointment reminder – {a.ClinicName}, {when}";
        var intro = soon
            ? (tr ? "Randevunuz birazdan başlıyor. Ayrıntılar aşağıdadır." : "Your appointment starts soon. Details are below.")
            : (tr ? "Yaklaşan randevunuzu hatırlatmak isteriz." : "This is a reminder of your upcoming appointment.");
        return Build(to, name, a, subject, intro, a.CanChange ? manageLink : null, callIfLocked: true);
    }

    /// <summary>Çok seanslı tedavide randevusu olmayan seans yaklaşıyor: "sonraki seansınızı planlayın".</summary>
    public static OutgoingMessage NextSession(string to, string name, Language lang, string clinicName, string? clinicPhone, string treatment,
        int sessionNo, int sessionCount, DateOnly plannedDate, string? bookingLink)
    {
        var tr = lang == Language.Tr;
        var date = plannedDate.ToString(tr ? "dd.MM.yyyy" : "dd/MM/yyyy", CultureInfo.InvariantCulture);
        var subject = tr ? $"Sonraki seansınızı planlayın – {clinicName}" : $"Plan your next session – {clinicName}";
        var intro = tr
            ? $"{treatment} tedavinizin {sessionNo}/{sessionCount}. seansı {date} civarında planlanmıştı ancak henüz randevunuz yok."
            : $"Session {sessionNo}/{sessionCount} of your {treatment} treatment was planned for around {date}, but you do not have an appointment yet.";
        return Invite(to, name, lang, clinicName, clinicPhone, subject, intro, bookingLink);
    }

    /// <summary>
    /// Son tamamlanan randevudan 6 ay sonra kontrol hatırlatması (klinik ayarı açık ve hasta onay vermişse). Altında tek tıkla
    /// "bu hatırlatmaları almak istemiyorum" bağlantısı (<paramref name="unsubscribeLink"/>).
    /// </summary>
    public static OutgoingMessage Checkup(string to, string name, Language lang, string clinicName, string? clinicPhone, string? bookingLink,
        string unsubscribeLink)
    {
        var tr = lang == Language.Tr;
        var subject = tr ? $"Kontrol zamanınız geldi – {clinicName}" : $"Time for your check-up – {clinicName}";
        var intro = tr
            ? "Son ziyaretinizin üzerinden yaklaşık 6 ay geçti. Düzenli kontrol için uygun bir zamanda randevu alabilirsiniz."
            : "About 6 months have passed since your last visit. You can book a routine check-up at a convenient time.";
        return Invite(to, name, lang, clinicName, clinicPhone, subject, intro, bookingLink, unsubscribeLink);
    }

    private static OutgoingMessage Invite(string to, string name, Language lang, string clinicName, string? clinicPhone, string subject,
        string intro, string? bookingLink, string? unsubscribeLink = null)
    {
        var tr = lang == Language.Tr;
        var hello = tr ? $"Merhaba {name}," : $"Hello {name},";
        var call = clinicPhone is null ? null : tr ? $"Telefonla randevu için: {clinicPhone}" : $"To book by phone: {clinicPhone}";
        var button = tr ? "Randevu al" : "Book an appointment";
        var optOut = unsubscribeLink is not null
            ? (tr ? "Bu e-postayı, randevu alırken kontrol hatırlatması istediğiniz için aldınız." : "You received this email because you asked for check-up reminders when booking.")
            : tr
                ? "Bu e-postayı kliniğinizdeki randevu kaydınız nedeniyle aldınız. Bu tür hatırlatmalar istemiyorsanız bu e-postayı yanıtlayarak kliniğe bildirebilirsiniz."
                : "You received this email because of your appointment record at the clinic. If you do not want such reminders, reply to this email to let the clinic know.";
        var unsubscribeText = tr ? "Bu hatırlatmaları almak istemiyorum" : "I do not want these reminders";
        var html = EmailTemplates.Layout($"""
            <p>{E(hello)}</p>
            <p>{E(intro)}</p>
            {(bookingLink is null ? "" : $"<p><a href=\"{E(bookingLink)}\" style=\"background:#5B4FD1;color:#fff;padding:12px 20px;border-radius:8px;text-decoration:none;display:inline-block\">{E(button)}</a></p>")}
            {(call is null ? "" : $"<p>{E(call)}</p>")}
            <p style="color:#6b6b7b;font-size:13px">{E(optOut)}{(unsubscribeLink is null ? "" : $" <a href=\"{E(unsubscribeLink)}\" style=\"color:#5B4FD1\">{E(unsubscribeText)}</a>")}</p>
            """, clinicName);
        var text = $"{hello}\n\n{intro}" + (bookingLink is null ? "" : $"\n\n{button}: {bookingLink}") + (call is null ? "" : $"\n{call}") + $"\n\n{optOut}"
                   + (unsubscribeLink is null ? "" : $"\n{unsubscribeText}: {unsubscribeLink}");
        return new OutgoingMessage(NotificationChannel.Email, to, name, subject, html, text);
    }

    private static OutgoingMessage Build(string to, string name, PatientAppointmentDto a, string subject, string intro, string? manageLink,
        bool callIfLocked = false)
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
        var locked = manageLink is null && callIfLocked
            ? (tr ? "Online değişiklik süresi geçti; değişiklik veya iptal için lütfen kliniği arayın." : "The online change period has passed; please call the clinic to change or cancel.")
            : null;
        var manageHtml = manageLink is null ? (locked is null ? "" : $"<p>{E(locked)}</p>") : $"""
            <p>{E(manageText!)}</p>
            <p><a href="{E(manageLink)}" style="background:#5B4FD1;color:#fff;padding:12px 20px;border-radius:8px;text-decoration:none;display:inline-block">{E(button)}</a></p>
            """;
        var html = EmailTemplates.Layout($"""
            <p>{E(hello)}</p>
            <p>{E(intro)}</p>
            <table style="border-collapse:collapse;margin:12px 0">{table}</table>
            {manageHtml}
            """, a.ClinicName);
        var text = $"{hello}\n\n{intro}\n\n{string.Join("\n", rows.Select(r => $"{r.Label}: {r.Value}"))}"
                   + (manageLink is null ? (locked is null ? "" : $"\n\n{locked}") : $"\n\n{manageText}\n{manageLink}");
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
