using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Common;
using PlanMi.Application.Notifications;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;
using PlanMi.Infrastructure.Persistence;
using PlanMi.Jobs.Notifications;

namespace PlanMi.IntegrationTests;

/// <summary>4.1 bildirimler: anında gönderim, gönderici/yanıt adresi, yeniden deneme, günlük sınır, hatırlatma zamanlaması.</summary>
[Collection(ApiCollection.Name)]
public class NotificationTests(PlanMiFactory f)
{
    private readonly TestApi _api = new(f);

    private static readonly DateOnly Monday = NextMonday();
    private static DateOnly NextMonday()
    {
        var d = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(14);
        while (d.DayOfWeek != DayOfWeek.Monday) d = d.AddDays(1);
        return d;
    }
    private static string At(string hhmm, int addDays = 0) => $"{Monday.AddDays(addDays):yyyy-MM-dd}T{hhmm}:00+03:00";
    private static DateTime Utc(string hhmm, int addDays = 0) => DateTimeOffset.Parse(At(hhmm, addDays)).UtcDateTime;

    private sealed record Clinic(HttpClient Admin, Guid ClinicId, string Name, Guid Dentist, Guid Exam, Guid Canal);

    private async Task<Clinic> Setup(string? clinicEmail = "info@klinik.example")
    {
        var (id, email, pw) = await _api.CreateClinicWithAdmin();
        var admin = await _api.As(email, pw);
        var s = await (await admin.GetAsync("/api/v1/clinic/settings")).ReadAs<JsonElement>();
        Assert.Equal(HttpStatusCode.OK, (await admin.PutJson("/api/v1/clinic/settings", new
        {
            name = s.GetProperty("name").GetString(), defaultLanguage = "Tr", phone = "0216 000 00 00", email = clinicEmail,
            address = "Moda Cd. 1", city = "İstanbul", district = "Kadıköy", slotStepMinutes = 15, onlineBookingAutoConfirm = true,
            patientChangeDeadlineHours = 24, reminder2hEnabled = true, patientDataRetentionMonths = 120, complaintRetentionDays = 365,
        })).StatusCode);
        var dentist = (await (await admin.PostJson("/api/v1/clinic/dentists", new
        {
            fullName = "Dt. Bildirim", isBookableOnline = true, isVisibleOnPage = true, isActive = true,
        })).ReadAs<JsonElement>()).GetProperty("id").GetGuid();
        var week = Enumerable.Range(1, 5).Select(d => new
        {
            dayOfWeek = ((DayOfWeek)d).ToString(), working = new[] { new { start = "09:00:00", end = "18:00:00" } }, breaks = Array.Empty<object>(),
        }).ToArray();
        Assert.Equal(HttpStatusCode.OK, (await admin.PutJson($"/api/v1/clinic/dentists/{dentist}/schedule", week)).StatusCode);
        var types = await (await admin.GetAsync("/api/v1/clinic/treatment-types")).ReadAs<JsonElement>();
        Guid Type(string tr) => types.EnumerateArray().First(t => t.GetProperty("name").GetProperty("tr").GetString() == tr).GetProperty("id").GetGuid();
        return new Clinic(admin, id, s.GetProperty("name").GetString()!, dentist, Type("Muayene"), Type("Kanal tedavisi"));
    }

    private static async Task<JsonElement> Book(Clinic c, string start, string? email, Guid? treatment = null, string name = "Bildirim Hasta",
        bool checkupConsent = false, Guid? seriesSessionId = null, Guid? patientId = null)
    {
        var res = await c.Admin.PostJson("/api/v1/clinic/appointments", new
        {
            patientId,
            patient = patientId is null ? new { fullName = name, phone = "0532 000 00 00", email, language = "Tr" } : null,
            treatmentTypeId = treatment ?? c.Exam, dentistId = c.Dentist, start, source = "Phone", informationNoticeConfirmed = true,
            checkupReminderConsent = checkupConsent, seriesSessionId,
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.ReadAs<JsonElement>()).GetProperty("appointment");
    }

    private static string NewEmail() => $"{TestApi.Unique("bildirim")}@example.com";
    private OutgoingMessage LastTo(string email) => f.Emails.Sent.Last(m => m.Recipient == email);

    private T WithDb<T>(Func<AppDbContext, T> read)
    {
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.DisableTenantGuard();
        return read(db);
    }

    private List<Notification> NotificationsOf(Guid appointmentId) =>
        WithDb(db => db.Notifications.IgnoreQueryFilters().Where(n => n.AppointmentId == appointmentId).OrderBy(n => n.CreatedAtUtc).ToList());

    private NotificationDispatcher Dispatcher => f.Services.GetRequiredService<NotificationDispatcher>();
    private NotificationScheduler Scheduler => f.Services.GetRequiredService<NotificationScheduler>();

    [Fact]
    public async Task Staff_changes_notify_patient_immediately_from_the_clinic_with_reply_to_the_clinic()
    {
        var c = await Setup();
        var email = NewEmail();
        var a = await Book(c, At("10:00"), email);
        var id = a.GetProperty("id").GetGuid();

        var booked = LastTo(email);
        Assert.StartsWith("Randevunuz onaylandı", booked.Subject);
        Assert.Equal(c.Name, booked.SenderClinicName); // görünen ad: "{Klinik} · PlanMi" (SMTP gönderici birleştirir)
        Assert.Equal("info@klinik.example", booked.ReplyTo);
        Assert.Contains("http://web.test/randevu#t=", booked.TextBody);
        Assert.Contains($"{Monday:dd.MM.yyyy} 10:00", booked.TextBody);
        var n = Assert.Single(NotificationsOf(id));
        Assert.Equal((NotificationKind.AppointmentBooked, NotificationStatus.Sent, 1), (n.Kind, n.Status, n.Attempts));

        // Taşıma → yeni saatle değişiklik e-postası; e-postadaki her bağlantı yeni bitişe kadar geçerli.
        var moved = await c.Admin.PostJson($"/api/v1/clinic/appointments/{id}/move", new { version = a.GetProperty("version").GetGuid(), start = At("11:00") });
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        var rescheduled = LastTo(email);
        Assert.StartsWith("Randevunuz değiştirildi", rescheduled.Subject);
        Assert.Contains($"{Monday:dd.MM.yyyy} 11:00", rescheduled.TextBody);
        Assert.All(WithDb(db => db.AppointmentAccessTokens.IgnoreQueryFilters().Where(t => t.AppointmentId == id).ToList()),
            t => Assert.Equal(Utc("11:30"), t.ExpiresAtUtc));

        // Klinik iptali → "klinik tarafından" metni, bağlantı yok.
        var version = (await moved.ReadAs<JsonElement>()).GetProperty("appointment").GetProperty("version").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await c.Admin.PostJson($"/api/v1/clinic/appointments/{id}/status",
            new { version, status = "Cancelled", reason = "Hekim izinli" })).StatusCode);
        var cancelled = LastTo(email);
        Assert.StartsWith("Randevunuz iptal edildi", cancelled.Subject);
        Assert.Contains("klinik tarafından iptal edildi", cancelled.TextBody);
        Assert.DoesNotContain("#t=", cancelled.TextBody);
        Assert.DoesNotContain("Hekim izinli", cancelled.TextBody); // iç gerekçe hastaya gitmez
        Assert.Equal(3, NotificationsOf(id).Count(x => x.Status == NotificationStatus.Sent));

        // E-postası olmayan hastaya bildirim satırı bile oluşmaz.
        var noMail = await Book(c, At("14:00"), null, name: "Telefonlu Hasta");
        Assert.Empty(NotificationsOf(noMail.GetProperty("id").GetGuid()));
    }

    [Fact]
    public async Task Without_clinic_email_there_is_no_reply_to()
    {
        var c = await Setup(clinicEmail: null);
        var email = NewEmail();
        await Book(c, At("10:00"), email);
        Assert.Null(LastTo(email).ReplyTo);
        Assert.Equal(c.Name, LastTo(email).SenderClinicName);
    }

    [Fact]
    public async Task Failed_sending_never_breaks_the_booking_and_is_retried()
    {
        var c = await Setup();
        var transientEmail = NewEmail();
        var permanentEmail = NewEmail();
        f.Emails.FailWith = m =>
            m.Recipient == transientEmail ? new NotificationDeliveryException(true, "smtp.421")
            : m.Recipient == permanentEmail ? new NotificationDeliveryException(false, "smtp.550") : null;
        try
        {
            // Geçici hata (ör. Brevo günlük kotası / sağlayıcıya ulaşılamadı): randevu oluşur, bildirim deneme saymadan bekler.
            var t = await Book(c, At("10:00"), transientEmail);
            var tn = Assert.Single(NotificationsOf(t.GetProperty("id").GetGuid()));
            Assert.Equal((NotificationStatus.Pending, 0, "smtp.421"), (tn.Status, tn.Attempts, tn.LastError));
            Assert.True(tn.NextAttemptAtUtc > DateTime.UtcNow.AddMinutes(25));
            Assert.Equal(0, await Dispatcher.DispatchAsync([tn.Id], DateTime.UtcNow.AddMinutes(10), default)); // vakti gelmedi

            // Kalıcı hata: en fazla 3 deneme (15 dk, 2 saat arayla), sonra Failed.
            var p = await Book(c, At("11:00"), permanentEmail);
            var pid = p.GetProperty("id").GetGuid();
            var pn = Assert.Single(NotificationsOf(pid));
            Assert.Equal((NotificationStatus.Pending, 1), (pn.Status, pn.Attempts));
            await Dispatcher.DispatchAsync([pn.Id], DateTime.UtcNow.AddMinutes(16), default);
            Assert.Equal((NotificationStatus.Pending, 2), (NotificationsOf(pid)[0].Status, NotificationsOf(pid)[0].Attempts));
            await Dispatcher.DispatchAsync([pn.Id], DateTime.UtcNow.AddHours(2.5), default);
            pn = NotificationsOf(pid)[0];
            Assert.Equal((NotificationStatus.Failed, 3, "smtp.550"), (pn.Status, pn.Attempts, pn.LastError));
            Assert.Equal(0, await Dispatcher.DispatchAsync([pn.Id], DateTime.UtcNow.AddDays(1), default));

            // Sağlayıcı düzelince geçici hatadaki bildirim gider.
            f.Emails.FailWith = null;
            Assert.Equal(1, await Dispatcher.DispatchAsync([tn.Id], DateTime.UtcNow.AddMinutes(31), default));
            Assert.Equal(NotificationStatus.Sent, NotificationsOf(t.GetProperty("id").GetGuid())[0].Status);
            Assert.StartsWith("Randevunuz onaylandı", LastTo(transientEmail).Subject);
        }
        finally { f.Emails.FailWith = null; }
    }

    [Fact]
    public async Task Daily_limit_defers_the_queue_to_the_next_day_and_reserves_room_for_codes()
    {
        var c = await Setup();
        var email = NewEmail();
        var before = WithDb(db => db.EmailDailyUsages.Where(x => x.DateUtc == DateOnly.FromDateTime(DateTime.UtcNow)).Select(x => x.Count).FirstOrDefault());
        f.Emails.FailWith = m => m.Recipient == email ? new NotificationDeliveryException(true, "smtp.421") : null;
        Guid nid;
        try { nid = Assert.Single(NotificationsOf((await Book(c, At("10:00"), email)).GetProperty("id").GetGuid())).Id; }
        finally { f.Emails.FailWith = null; }
        await Book(c, At("11:00"), NewEmail()); // başarılı gönderim sayaca yazılır
        Assert.True(WithDb(db => db.EmailDailyUsages.Single(x => x.DateUtc == DateOnly.FromDateTime(DateTime.UtcNow)).Count) > before);

        // Sınır 5, anında e-postalara 2 ayrılmış → kuyruk günde en fazla 3 gönderir. Bugün 3 gitmiş: kuyruk ertesi güne kalır.
        var day = new DateTime(2031, 3, 3, 8, 0, 0, DateTimeKind.Utc);
        WithDb(db => { db.EmailDailyUsages.Add(new EmailDailyUsage { DateUtc = DateOnly.FromDateTime(day), Count = 3 }); return db.SaveChanges(); });
        var limited = new NotificationDispatcher(f.Services.GetRequiredService<IServiceScopeFactory>(), f.Services.GetRequiredService<IClock>(),
            Options.Create(new EmailDeliveryOptions { DailyLimit = 5, ImmediateReserve = 2 }), f.Services.GetRequiredService<IOptions<AppOptions>>(),
            NullLogger<NotificationDispatcher>.Instance);
        Assert.Equal(0, await limited.DispatchAsync([nid], day, default));
        var n = WithDb(db => db.Notifications.IgnoreQueryFilters().Single(x => x.Id == nid));
        Assert.Equal((NotificationStatus.Pending, "quota.daily", new DateTime(2031, 3, 4, 0, 5, 0)), (n.Status, n.LastError, n.NextAttemptAtUtc));
        // Ertesi gün sayaç sıfırdan başlar ve kuyruk işlenir (randevu bu tarihte geçmişte kaldığı için atlanır).
        await limited.DispatchAsync([nid], day.AddDays(1), default);
        Assert.Equal((NotificationStatus.Skipped, "appointment.past"),
            WithDb(db => db.Notifications.IgnoreQueryFilters().Where(x => x.Id == nid).Select(x => new { x.Status, x.LastError }).AsEnumerable()
                .Select(x => (x.Status, x.LastError)).Single()));
    }

    [Fact]
    public async Task Reminders_24h_and_2h_are_sent_once_and_follow_rescheduling()
    {
        var c = await Setup();
        var email = NewEmail();
        var a = await Book(c, At("10:00"), email);
        var id = a.GetProperty("id").GetGuid();
        var start = Utc("10:00");

        // 25 saat kala henüz yok; 23 saat kala 24 saat hatırlatması (bir kez).
        await Scheduler.ScheduleAsync(start.AddHours(-25), default);
        Assert.DoesNotContain(NotificationsOf(id), n => n.Kind == NotificationKind.Reminder24h);
        await Scheduler.ScheduleAsync(start.AddHours(-23), default);
        await Scheduler.ScheduleAsync(start.AddHours(-22.5), default);
        var r24 = Assert.Single(NotificationsOf(id), n => n.Kind == NotificationKind.Reminder24h);
        Assert.Equal(1, await Dispatcher.DispatchAsync([r24.Id], start.AddHours(-22.5), default));
        var mail = LastTo(email);
        Assert.StartsWith("Randevu hatırlatması", mail.Subject);
        Assert.Contains($"{Monday:dd.MM.yyyy} 10:00", mail.Subject);
        // Değişiklik süresi (24 saat) geçti: bağlantı yerine "kliniği arayın".
        Assert.DoesNotContain("#t=", mail.TextBody);
        Assert.Contains("kliniği arayın", mail.TextBody);

        // 2 saat kala ikinci hatırlatma.
        await Scheduler.ScheduleAsync(start.AddMinutes(-90), default);
        var r2 = Assert.Single(NotificationsOf(id), n => n.Kind == NotificationKind.Reminder2h);
        await Dispatcher.DispatchAsync([r2.Id], start.AddMinutes(-90), default);
        Assert.Contains("birazdan", LastTo(email).TextBody);

        // Kuyruktaki hatırlatma gönderilmeden randevu taşınırsa eski hatırlatma atlanır, yeni saat için yenisi oluşur.
        var b = await Book(c, At("14:00"), NewEmail(), name: "Taşınan Hasta");
        var bid = b.GetProperty("id").GetGuid();
        await Scheduler.ScheduleAsync(Utc("14:00").AddHours(-23), default);
        var old = Assert.Single(NotificationsOf(bid), n => n.Kind == NotificationKind.Reminder24h);
        Assert.Equal(HttpStatusCode.OK, (await c.Admin.PostJson($"/api/v1/clinic/appointments/{bid}/move",
            new { version = b.GetProperty("version").GetGuid(), start = At("15:00") })).StatusCode);
        await Dispatcher.DispatchAsync([old.Id], Utc("14:00").AddHours(-22), default);
        Assert.Equal((NotificationStatus.Skipped, "appointment.changed"),
            NotificationsOf(bid).Where(n => n.Id == old.Id).Select(n => (n.Status, n.LastError)).Single());
        await Scheduler.ScheduleAsync(Utc("15:00").AddHours(-23), default);
        Assert.Equal(2, NotificationsOf(bid).Count(n => n.Kind == NotificationKind.Reminder24h));
    }

    [Fact]
    public async Task No_24h_reminder_when_the_time_was_set_within_a_day_and_none_for_cancelled()
    {
        var c = await Setup();
        var email = NewEmail();
        var a = await Book(c, At("10:00"), email);
        var id = a.GetProperty("id").GetGuid();
        var start = Utc("10:00");
        // Randevu başlangıcından 10 saat önce alınmış gibi: hasta onay e-postasını zaten aldı.
        WithDb(db => db.AppointmentStatusHistory.IgnoreQueryFilters().Where(h => h.AppointmentId == id)
            .ExecuteUpdate(u => u.SetProperty(h => h.CreatedAtUtc, start.AddHours(-10))));
        await Scheduler.ScheduleAsync(start.AddHours(-9), default);
        Assert.DoesNotContain(NotificationsOf(id), n => n.Kind == NotificationKind.Reminder24h);
        await Scheduler.ScheduleAsync(start.AddHours(-1), default);
        // 2 saat hatırlatması yine gider (son 24 saatte alınan randevuda yalnızca 24 saat hatırlatması atlanır).
        var r2 = Assert.Single(NotificationsOf(id), n => n.Kind == NotificationKind.Reminder2h);
        await Dispatcher.DispatchAsync([r2.Id], start.AddHours(-1), default);
        Assert.Equal(NotificationStatus.Sent, NotificationsOf(id).Single(n => n.Id == r2.Id).Status);
        Assert.StartsWith("Randevu hatırlatması", LastTo(email).Subject);
        Assert.Contains("birazdan", LastTo(email).TextBody);

        // Klinik 2 saat hatırlatmasını kapattıysa gönderilmez.
        var late = await Book(c, At("16:00"), NewEmail(), name: "Ayarlı Hasta");
        WithDb(db => db.Clinics.Where(x => x.Id == c.ClinicId).ExecuteUpdate(u => u.SetProperty(x => x.Reminder2hEnabled, false)));
        await Scheduler.ScheduleAsync(Utc("16:00").AddHours(-1), default);
        Assert.DoesNotContain(NotificationsOf(late.GetProperty("id").GetGuid()), n => n.Kind == NotificationKind.Reminder2h);

        // İptal edilmiş randevuda hatırlatma yok.
        var b = await Book(c, At("15:00"), NewEmail(), name: "İptal Hasta");
        var bid = b.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await c.Admin.PostJson($"/api/v1/clinic/appointments/{bid}/status",
            new { version = b.GetProperty("version").GetGuid(), status = "Cancelled" })).StatusCode);
        await Scheduler.ScheduleAsync(Utc("15:00").AddHours(-23), default);
        Assert.DoesNotContain(NotificationsOf(bid), n => n.Kind is NotificationKind.Reminder24h or NotificationKind.Reminder2h);
    }

    [Fact]
    public async Task Next_session_reminder_for_unbooked_session_during_the_day()
    {
        var c = await Setup();
        var email = NewEmail();
        var first = await Book(c, At("09:00"), email, c.Canal, "Seri Hasta");
        var series = await (await c.Admin.PostJson("/api/v1/clinic/series", new { fromAppointmentId = first.GetProperty("id").GetGuid() })).ReadAs<JsonElement>();
        var s2 = series.GetProperty("sessions")[1].GetProperty("id").GetGuid();
        var s3 = series.GetProperty("sessions")[2].GetProperty("id").GetGuid();
        List<Notification> Of(Guid session) => WithDb(db => db.Notifications.IgnoreQueryFilters().Where(n => n.SeriesSessionId == session).ToList());

        // Gece (klinik saatiyle 23:00) gönderilmez; gündüz 2. seans (7 günden az kaldı) için bir kez, 3. seans için henüz değil.
        await Scheduler.ScheduleAsync(Utc("23:00", 3), default);
        Assert.Empty(Of(s2));
        await Scheduler.ScheduleAsync(Utc("12:00", 3), default);
        await Scheduler.ScheduleAsync(Utc("15:00", 3), default);
        var n = Assert.Single(Of(s2));
        Assert.Empty(Of(s3));
        await Dispatcher.DispatchAsync([n.Id], Utc("12:00", 3), default);
        var mail = LastTo(email);
        Assert.StartsWith("Sonraki seansınızı planlayın", mail.Subject);
        Assert.Contains("2/3", mail.TextBody);
        Assert.Contains("0216 000 00 00", mail.TextBody);
        Assert.DoesNotContain("/klinik/", mail.TextBody); // tanıtım sayfası yayında değil: online randevu bağlantısı yok

        // Yalnızca henüz randevu verilmemiş seansa: 3. seans kuyruğa girdikten sonra randevuya bağlanırsa gönderilmez,
        // randevusu olan seans için de yeni davet oluşmaz.
        await Scheduler.ScheduleAsync(Utc("12:00", 10), default);
        var n3 = Assert.Single(Of(s3));
        await Book(c, At("11:00", 14), email, c.Canal, "Seri Hasta", seriesSessionId: s3, patientId: first.GetProperty("patientId").GetGuid());
        await Dispatcher.DispatchAsync([n3.Id], Utc("12:00", 10), default);
        var skipped = Assert.Single(Of(s3));
        Assert.Equal(NotificationStatus.Skipped, skipped.Status);
        Assert.Equal("session.booked", skipped.LastError);
        await Scheduler.ScheduleAsync(Utc("12:00", 11), default);
        Assert.Single(Of(s3));
    }

    [Fact]
    public async Task Checkup_reminder_only_with_consent_when_enabled_and_one_click_unsubscribe()
    {
        var c = await Setup();
        // Varsayılan kapalı.
        Assert.False(WithDb(db => db.Clinics.Single(x => x.Id == c.ClinicId).CheckupReminderEnabled));
        var email = NewEmail();
        var a = await Book(c, At("10:00"), email, checkupConsent: true);
        var id = a.GetProperty("id").GetGuid();
        var patientId = WithDb(db => db.Appointments.IgnoreQueryFilters().Single(x => x.Id == id).PatientId);
        var consent = WithDb(db => db.ConsentRecords.IgnoreQueryFilters().Single(x => x.AppointmentId == id && x.Kind == ConsentKind.CheckupReminder));
        Assert.True(consent.Granted);
        Assert.Equal(ConsentChannel.Staff, consent.Channel);
        Assert.NotNull(consent.RecordedByUserId);
        // Onay vermeyen hasta (kutu işaretsiz): onay satırı yok.
        var noConsent = await Book(c, At("11:00"), NewEmail(), name: "Onaysız Hasta");
        var nid = noConsent.GetProperty("id").GetGuid();
        var noConsentPatient = WithDb(db => db.Appointments.IgnoreQueryFilters().Single(x => x.Id == nid).PatientId);
        Assert.False(WithDb(db => db.ConsentRecords.IgnoreQueryFilters().Any(x => x.AppointmentId == nid && x.Kind == ConsentKind.CheckupReminder)));
        WithDb(db => db.Appointments.IgnoreQueryFilters().Where(x => x.Id == id || x.Id == nid)
            .ExecuteUpdate(u => u.SetProperty(x => x.Status, AppointmentStatus.Completed)));
        List<Notification> Checkups(Guid patient) => WithDb(db => db.Notifications.IgnoreQueryFilters()
            .Where(n => n.PatientId == patient && n.Kind == NotificationKind.CheckupReminder).ToList());

        var noon = new TimeOnly(9, 0); // UTC 09:00 = İstanbul 12:00
        var fiveMonths = Monday.AddMonths(5).ToDateTime(noon, DateTimeKind.Utc);
        var sixAndHalf = Monday.AddMonths(6).AddDays(15).ToDateTime(noon, DateTimeKind.Utc);
        var eightMonths = Monday.AddMonths(8).ToDateTime(noon, DateTimeKind.Utc);

        // Klinik ayarı kapalıyken (varsayılan) onaylı hastaya da gitmez.
        await Scheduler.ScheduleAsync(sixAndHalf, default);
        Assert.Empty(Checkups(patientId));
        WithDb(db => db.Clinics.Where(x => x.Id == c.ClinicId).ExecuteUpdate(u => u.SetProperty(x => x.CheckupReminderEnabled, true)));
        await Scheduler.ScheduleAsync(fiveMonths, default);
        Assert.Empty(Checkups(patientId));
        await Scheduler.ScheduleAsync(sixAndHalf, default);
        await Scheduler.ScheduleAsync(sixAndHalf.AddDays(1), default);
        var n = Assert.Single(Checkups(patientId));
        Assert.Empty(Checkups(noConsentPatient)); // ayar açık olsa da onaysız hastaya yok
        await Dispatcher.DispatchAsync([n.Id], sixAndHalf, default);
        var mail = LastTo(email);
        Assert.StartsWith("Kontrol zamanınız geldi", mail.Subject);
        Assert.DoesNotContain("yanıtlayarak", mail.TextBody);
        var m = System.Text.RegularExpressions.Regex.Match(mail.TextBody!, @"Bu hatırlatmaları almak istemiyorum: \S+/hatirlatma-iptal#t=(\S+)");
        Assert.True(m.Success, mail.TextBody);
        var token = Uri.UnescapeDataString(m.Groups[1].Value);

        // Tek tıkla abonelikten çıkma: belirteç randevuyu yönetemez; iki kez tıklamak güvenli; yeni satır Granted=false.
        var anon = f.CreateClient();
        var manage = new HttpRequestMessage(HttpMethod.Get, "/api/v1/public/appointments/manage");
        manage.Headers.Add("X-Appointment-Token", token);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.SendAsync(manage)).StatusCode);
        for (var i = 0; i < 2; i++)
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/public/reminders/unsubscribe");
            req.Headers.Add("X-Appointment-Token", token);
            var res = await anon.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Equal(c.Name, (await res.ReadAs<JsonElement>()).GetProperty("clinicName").GetString());
        }
        var records = WithDb(db => db.ConsentRecords.IgnoreQueryFilters().Where(x => x.PatientId == patientId && x.Kind == ConsentKind.CheckupReminder)
            .OrderBy(x => x.CreatedAtUtc).ToList());
        Assert.Equal([true, false], records.Select(r => r.Granted));
        Assert.Equal(ConsentChannel.Online, records[1].Channel);
        Assert.True(WithDb(db => db.AuditLogs.IgnoreQueryFilters().Any(x => x.Action == "patient.checkupReminder.optOut" && x.EntityId == patientId.ToString())));
        var bad = new HttpRequestMessage(HttpMethod.Post, "/api/v1/public/reminders/unsubscribe");
        bad.Headers.Add("X-Appointment-Token", "gecersiz");
        Assert.Equal(HttpStatusCode.NotFound, (await anon.SendAsync(bad)).StatusCode);

        // Onayını geri alan hastaya sonraki ziyaretinden sonra da gitmez; kuyruktaki bekleyen bildirim atlanır.
        WithDb(db => db.Notifications.IgnoreQueryFilters().Where(x => x.Id == n.Id)
            .ExecuteUpdate(u => u.SetProperty(x => x.Status, NotificationStatus.Pending).SetProperty(x => x.DedupKey, "test:" + Guid.NewGuid())));
        await Dispatcher.DispatchAsync([n.Id], sixAndHalf, default);
        Assert.Equal("checkup.noConsent", Checkups(patientId).Single(x => x.Id == n.Id).LastError);

        // 7 aydan eski ziyaret için toplu geriye dönük e-posta yok; anonimleştirilmiş hastaya hiç yok.
        var other = await Book(c, At("12:00"), NewEmail(), name: "Eski Hasta", checkupConsent: true);
        var oid = other.GetProperty("id").GetGuid();
        var otherPatient = WithDb(db => db.Appointments.IgnoreQueryFilters().Single(x => x.Id == oid).PatientId);
        WithDb(db => db.Appointments.IgnoreQueryFilters().Where(x => x.Id == oid).ExecuteUpdate(u => u.SetProperty(x => x.Status, AppointmentStatus.Completed)));
        await Scheduler.ScheduleAsync(eightMonths, default);
        Assert.Empty(Checkups(otherPatient));
        WithDb(db => db.Patients.IgnoreQueryFilters().Where(x => x.Id == otherPatient).ExecuteUpdate(u => u.SetProperty(x => x.IsAnonymized, true)));
        await Scheduler.ScheduleAsync(Monday.AddMonths(6).AddDays(16).ToDateTime(noon, DateTimeKind.Utc), default);
        Assert.Empty(Checkups(otherPatient));
    }
}
