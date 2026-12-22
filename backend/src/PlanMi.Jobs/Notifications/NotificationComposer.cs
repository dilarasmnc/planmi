using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Booking;
using PlanMi.Application.Common;
using PlanMi.Application.Consent;
using PlanMi.Application.Emails;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Jobs.Notifications;

/// <param name="IssuedToken">E-postadaki yönetim bağlantısı için bu gönderimde oluşturulan belirteç (gönderim başarısızsa geri alınır).</param>
/// <param name="DataRequestToken">E-postanın altındaki "verilerimin silinmesini istiyorum" belirteci (gönderim başarısızsa geri alınır).</param>
public sealed record ComposedNotification(OutgoingMessage? Message, string? SkipReason, AppointmentAccessToken? IssuedToken = null,
    AppointmentAccessToken? DataRequestToken = null)
{
    public static ComposedNotification Skip(string reason) => new(null, reason);
}

/// <summary>
/// Bildirimin e-postasını gönderim anındaki güncel veriden üretir veya neden artık gönderilmeyeceğini söyler.
/// Görünen gönderici klinik adı, yanıt adresi kliniğin e-postası. Şikâyet/not hiçbir e-postaya girmez.
/// </summary>
public static class NotificationComposer
{
    public const int UnsubscribeLinkDays = 365;

    public static async Task<ComposedNotification> ComposeAsync(IAppDbContext db, Notification n, DateTime now, string publicWebUrl, CancellationToken ct)
    {
        var c = await db.Clinics.AsNoTracking().FirstOrDefaultAsync(x => x.Id == n.ClinicId, ct);
        if (n.Kind is NotificationKind.DataRequestReceived or NotificationKind.DataRequestCompleted or NotificationKind.DataRequestRejected)
            return c is null ? ComposedNotification.Skip("clinic.missing") : await DataRequestAsync(db, n, c, ct);
        if (c is null || c.Status != ClinicStatus.Active) return ComposedNotification.Skip("clinic.inactive");
        var p = n.PatientId is { } pid
            ? await db.Patients.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == pid && x.ClinicId == c.Id, ct)
            : null;
        if (p is null || p.IsAnonymized || string.IsNullOrWhiteSpace(p.Email)) return ComposedNotification.Skip("patient.unavailable");
        var to = p.Email!;
        var web = publicWebUrl.TrimEnd('/');

        var result = n.Kind switch
        {
            NotificationKind.NextSessionReminder => await NextSessionAsync(db, n, c, p, to, now, web, ct),
            NotificationKind.CheckupReminder => await CheckupAsync(db, c, p, to, now, web, ct),
            NotificationKind.SatisfactionSurvey => await SurveyAsync(db, n, c, p, to, now, web, ct),
            _ => await AppointmentAsync(db, n, c, p, to, now, web, ct),
        };
        if (result.Message is null) return result;
        // KVKK (4.3): her hasta e-postasının altında "verilerimin silinmesini istiyorum" bağlantısı (ayrı amaçlı belirteç, 365 gün).
        var anchor = n.AppointmentId ?? await db.Appointments.IgnoreQueryFilters().Where(a => a.ClinicId == c.Id && a.PatientId == p.Id)
            .OrderByDescending(a => a.StartUtc).Select(a => (Guid?)a.Id).FirstOrDefaultAsync(ct);
        var message = result.Message;
        AppointmentAccessToken? drToken = null;
        if (anchor is { } aid)
        {
            var raw = Security.NewToken();
            drToken = new AppointmentAccessToken
            {
                ClinicId = c.Id, AppointmentId = aid, Purpose = AccessTokenPurpose.DataRequest, TokenHash = Security.Hash(raw),
                ExpiresAtUtc = now.AddDays(Application.Privacy.DataRetention.DataRequestLinkDays),
            };
            db.AppointmentAccessTokens.Add(drToken);
            message = PrivacyEmails.WithDataRequestLink(message,
                $"{web}/veri-silme{(n.Language == Language.En ? "?lang=en" : "")}#t={Uri.EscapeDataString(raw)}", n.Language);
        }
        return result with { Message = message with { SenderClinicName = c.Name, ReplyTo = c.Email }, DataRequestToken = drToken };
    }

    /// <summary>Silme talebi sonucu: hasta anonimleşmiş olabilir; alıcı ve dil bildirim satırından, içerik talepten.</summary>
    private static async Task<ComposedNotification> DataRequestAsync(IAppDbContext db, Notification n, Clinic c, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(n.Recipient)) return ComposedNotification.Skip("recipient.purged");
        var r = n.DataRequestId is { } rid
            ? await db.DataSubjectRequests.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == rid && x.ClinicId == c.Id, ct)
            : null;
        if (r is null) return ComposedNotification.Skip("dataRequest.missing");
        OutgoingMessage? m = n.Kind switch
        {
            NotificationKind.DataRequestReceived => PrivacyEmails.Received(n.Recipient, c.Name, n.Language),
            NotificationKind.DataRequestCompleted when r.Status == DataRequestStatus.Completed =>
                PrivacyEmails.Completed(n.Recipient, c.Name, r.CancelledAppointments, n.Language),
            NotificationKind.DataRequestRejected when r.Status == DataRequestStatus.Rejected =>
                PrivacyEmails.Rejected(n.Recipient, c.Name, c.Phone, r.RejectionReason ?? "", n.Language),
            _ => null,
        };
        return m is null ? ComposedNotification.Skip("dataRequest.changed")
            : new(m with { SenderClinicName = c.Name, ReplyTo = c.Email }, null);
    }

    private static async Task<ComposedNotification> AppointmentAsync(IAppDbContext db, Notification n, Clinic c, Patient p, string to,
        DateTime now, string web, CancellationToken ct)
    {
        if (n.AppointmentId is not { } aid) return ComposedNotification.Skip("appointment.missing");
        var dto = await PatientAppointmentView.LoadAsync(db, aid, c, now, ct);
        if (dto is null) return ComposedNotification.Skip("appointment.missing");
        if (dto.StartUtc <= now) return ComposedNotification.Skip("appointment.past");

        var cancelled = n.Kind is NotificationKind.AppointmentCancelledByPatient or NotificationKind.AppointmentCancelledByClinic;
        if (cancelled)
            return dto.Status == AppointmentStatus.Cancelled
                ? new(BookingEmails.Cancelled(to, p.FullName, dto, byClinic: n.Kind == NotificationKind.AppointmentCancelledByClinic), null)
                : ComposedNotification.Skip("appointment.notCancelled");

        if (dto.Status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed)) return ComposedNotification.Skip("appointment.notActive");
        // Randevu kuyruğa girdikten sonra yeniden taşındıysa bu bildirim eskidir (yeni değişikliğin kendi bildirimi var).
        if (n.AppointmentStartUtc is { } start && start != dto.StartUtc) return ComposedNotification.Skip("appointment.changed");

        var isReminder = n.Kind is NotificationKind.Reminder24h or NotificationKind.Reminder2h;
        if (isReminder && dto.Status != AppointmentStatus.Confirmed) return ComposedNotification.Skip("appointment.notConfirmed");
        if (n.Kind == NotificationKind.Reminder24h && dto.StartUtc - now < TimeSpan.FromHours(2)) return ComposedNotification.Skip("reminder.late");
        if (n.Kind == NotificationKind.AppointmentConfirmed && dto.Status != AppointmentStatus.Confirmed) return ComposedNotification.Skip("appointment.notConfirmed");

        AppointmentAccessToken? token = null;
        string? link = null;
        if (!isReminder || dto.CanChange)
        {
            var raw = Security.NewToken();
            token = new AppointmentAccessToken
            {
                ClinicId = c.Id, AppointmentId = aid, Purpose = AccessTokenPurpose.Manage, TokenHash = Security.Hash(raw), ExpiresAtUtc = dto.EndUtc,
            };
            db.AppointmentAccessTokens.Add(token);
            link = $"{web}/randevu{(dto.Language == Language.En ? "?lang=en" : "")}#t={Uri.EscapeDataString(raw)}";
        }

        var message = n.Kind switch
        {
            NotificationKind.AppointmentBooked => BookingEmails.Booked(to, p.FullName, dto, link!),
            NotificationKind.AppointmentConfirmed => BookingEmails.Confirmed(to, p.FullName, dto, link),
            NotificationKind.AppointmentRescheduled => BookingEmails.Rescheduled(to, p.FullName, dto, link!),
            NotificationKind.Reminder24h => BookingEmails.Reminder(to, p.FullName, dto, link, soon: false),
            NotificationKind.Reminder2h => BookingEmails.Reminder(to, p.FullName, dto, link, soon: true),
            _ => null,
        };
        if (message is null)
        {
            if (token is not null) db.AppointmentAccessTokens.Remove(token);
            return ComposedNotification.Skip("kind.unsupported");
        }
        return new(message, null, token);
    }

    /// <summary>Anket: randevu hâlâ "Geldi" ve henüz yanıtlanmamışsa; tek amaçlı, 7 gün geçerli belirteç (yanıtlanınca iptal edilir).</summary>
    private static async Task<ComposedNotification> SurveyAsync(IAppDbContext db, Notification n, Clinic c, Patient p, string to,
        DateTime now, string web, CancellationToken ct)
    {
        if (n.AppointmentId is not { } aid) return ComposedNotification.Skip("appointment.missing");
        var dto = await PatientAppointmentView.LoadAsync(db, aid, c, now, ct);
        if (dto is null) return ComposedNotification.Skip("appointment.missing");
        if (dto.Status != AppointmentStatus.Completed) return ComposedNotification.Skip("appointment.notCompleted");
        if (await db.SatisfactionSurveys.IgnoreQueryFilters().AnyAsync(s => s.ClinicId == c.Id && s.AppointmentId == aid, ct))
            return ComposedNotification.Skip("survey.answered");
        var raw = Security.NewToken();
        var token = new AppointmentAccessToken
        {
            ClinicId = c.Id, AppointmentId = aid, Purpose = AccessTokenPurpose.Survey, TokenHash = Security.Hash(raw),
            ExpiresAtUtc = now.AddDays(SatisfactionSurveyRules.LinkValidDays),
        };
        db.AppointmentAccessTokens.Add(token);
        var link = $"{web}/anket{(dto.Language == Language.En ? "?lang=en" : "")}#t={Uri.EscapeDataString(raw)}";
        return new(BookingEmails.Survey(to, p.FullName, dto, link), null, token);
    }

    private static async Task<ComposedNotification> NextSessionAsync(IAppDbContext db, Notification n, Clinic c, Patient p, string to,
        DateTime now, string web, CancellationToken ct)
    {
        var s = n.SeriesSessionId is { } sid
            ? await db.TreatmentSeriesSessions.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == sid && x.ClinicId == c.Id)
                .Select(x => new
                {
                    x.SessionNo, x.PlannedDate, x.AppointmentId, x.Series!.Status, x.Series.TreatmentTypeId, Treatment = x.Series.TreatmentType!.Name,
                    Count = x.Series.Sessions.Count,
                })
                .FirstOrDefaultAsync(ct)
            : null;
        if (s is null || s.Status != TreatmentSeriesStatus.Active) return ComposedNotification.Skip("series.inactive");
        if (s.AppointmentId is not null) return ComposedNotification.Skip("session.booked");
        if (s.PlannedDate < ClinicTime.Today(c, now)) return ComposedNotification.Skip("session.past");
        var link = await BookingLinkAsync(db, c, p.PreferredLanguage, web, s.TreatmentTypeId, ct);
        return new(BookingEmails.NextSession(to, p.FullName, p.PreferredLanguage, c.Name, c.Phone, s.Treatment.Get(p.PreferredLanguage) ?? "",
            s.SessionNo, s.Count, s.PlannedDate, link), null);
    }

    private static async Task<ComposedNotification> CheckupAsync(IAppDbContext db, Clinic c, Patient p, string to, DateTime now, string web,
        CancellationToken ct)
    {
        if (!c.CheckupReminderEnabled) return ComposedNotification.Skip("checkup.disabled");
        var hasFuture = await db.Appointments.IgnoreQueryFilters().AnyAsync(a => a.ClinicId == c.Id && a.PatientId == p.Id && a.StartUtc > now
            && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed), ct);
        if (hasFuture) return ComposedNotification.Skip("checkup.hasAppointment");
        if (!await CheckupConsent.HasAsync(db, c.Id, p.Id, ct)) return ComposedNotification.Skip("checkup.noConsent");
        var lastVisit = await db.Appointments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.ClinicId == c.Id && a.PatientId == p.Id && a.Status == AppointmentStatus.Completed)
            .OrderByDescending(a => a.StartUtc).Select(a => (Guid?)a.Id).FirstOrDefaultAsync(ct);
        if (lastVisit is not { } visitId) return ComposedNotification.Skip("checkup.noVisit");
        var link = await BookingLinkAsync(db, c, p.PreferredLanguage, web, null, ct);

        // Tek tıkla "bu hatırlatmaları almak istemiyorum": ayrı amaçlı belirteç (randevuyu yönetemez), 1 yıl geçerli.
        var raw = Security.NewToken();
        var token = new AppointmentAccessToken
        {
            ClinicId = c.Id, AppointmentId = visitId, Purpose = AccessTokenPurpose.Unsubscribe, TokenHash = Security.Hash(raw),
            ExpiresAtUtc = now.AddDays(UnsubscribeLinkDays),
        };
        db.AppointmentAccessTokens.Add(token);
        var unsubscribe = $"{web}/hatirlatma-iptal{(p.PreferredLanguage == Language.En ? "?lang=en" : "")}#t={Uri.EscapeDataString(raw)}";
        return new(BookingEmails.Checkup(to, p.FullName, p.PreferredLanguage, c.Name, c.Phone, link, unsubscribe), null, token);
    }

    /// <summary>Online randevu bağlantısı yalnızca tanıtım sayfası yayındaysa (yayında değilse e-postada yalnızca telefon).</summary>
    private static async Task<string?> BookingLinkAsync(IAppDbContext db, Clinic c, Language lang, string web, Guid? treatmentTypeId, CancellationToken ct)
    {
        if (!await db.ClinicPages.IgnoreQueryFilters().AnyAsync(x => x.ClinicId == c.Id && x.IsPublished, ct)) return null;
        var query = new List<string>();
        if (treatmentTypeId is { } t) query.Add($"tedavi={t}");
        if (lang == Language.En) query.Add("lang=en");
        return $"{web}/klinik/{c.Slug}/randevu{(query.Count == 0 ? "" : "?" + string.Join('&', query))}";
    }
}

/// <summary>Kliniğin yerel saati (bildirim zamanlaması).</summary>
public static class ClinicTime
{
    public static DateTime Local(Clinic c, DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZoneInfo.FindSystemTimeZoneById(c.TimeZoneId));

    public static DateOnly Today(Clinic c, DateTime utc) => DateOnly.FromDateTime(Local(c, utc));

    public static DateTime ToUtc(Clinic c, DateTime local) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), TimeZoneInfo.FindSystemTimeZoneById(c.TimeZoneId));
}
