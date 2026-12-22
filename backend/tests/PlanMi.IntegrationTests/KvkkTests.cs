using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Common;
using PlanMi.Application.Privacy;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;
using PlanMi.Infrastructure.Persistence;
using PlanMi.Jobs.Privacy;

namespace PlanMi.IntegrationTests;

/// <summary>
/// 4.3 KVKK: silme talebi akışı, anonimleştirme envanteri (CLAUDE.md → "Kişisel veri envanteri"), istatistiklerin korunması,
/// saklama süresi (30 gün ön bildirim), gece işi temizlikleri, kuru çalıştırma, 7./20. gün hatırlatmaları.
/// Gece işi testlerde yalnızca testin kliniğiyle çalıştırılır (<c>onlyClinicId</c>), paylaşılan veritabanında başka kliniğe dokunmaz.
/// </summary>
[Collection(ApiCollection.Name)]
public class KvkkTests(PlanMiFactory f)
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

    private sealed record Clinic(HttpClient Admin, Guid ClinicId, string AdminEmail, string Name, Guid Dentist, Guid Exam);

    private async Task<Clinic> Setup(int retentionMonths = 120)
    {
        var (id, email, pw) = await _api.CreateClinicWithAdmin();
        var admin = await _api.As(email, pw);
        var s = await (await admin.GetAsync("/api/v1/clinic/settings")).ReadAs<JsonElement>();
        Assert.Equal(HttpStatusCode.OK, (await admin.PutJson("/api/v1/clinic/settings", new
        {
            name = s.GetProperty("name").GetString(), defaultLanguage = "Tr", phone = "0216 000 00 00", email = "info@klinik.example",
            address = "Moda Cd. 1", city = "İstanbul", district = "Kadıköy", slotStepMinutes = 15, onlineBookingAutoConfirm = true,
            patientChangeDeadlineHours = 24, reminder2hEnabled = true, patientDataRetentionMonths = retentionMonths, complaintRetentionDays = 365,
        })).StatusCode);
        var dentist = (await (await admin.PostJson("/api/v1/clinic/dentists", new
        {
            fullName = "Dt. KVKK", isBookableOnline = true, isVisibleOnPage = true, isActive = true,
        })).ReadAs<JsonElement>()).GetProperty("id").GetGuid();
        var week = Enumerable.Range(1, 5).Select(d => new
        {
            dayOfWeek = ((DayOfWeek)d).ToString(), working = new[] { new { start = "09:00:00", end = "18:00:00" } }, breaks = Array.Empty<object>(),
        }).ToArray();
        Assert.Equal(HttpStatusCode.OK, (await admin.PutJson($"/api/v1/clinic/dentists/{dentist}/schedule", week)).StatusCode);
        var types = await (await admin.GetAsync("/api/v1/clinic/treatment-types")).ReadAs<JsonElement>();
        var exam = types.EnumerateArray().First(t => t.GetProperty("name").GetProperty("tr").GetString() == "Muayene").GetProperty("id").GetGuid();
        return new Clinic(admin, id, email, s.GetProperty("name").GetString()!, dentist, exam);
    }

    private static async Task<JsonElement> Book(Clinic c, string start, string? email, string name = "Silinecek Hasta", Guid? patientId = null,
        string? complaint = null, string? note = null)
    {
        var res = await c.Admin.PostJson("/api/v1/clinic/appointments", new
        {
            patientId,
            patient = patientId is null ? new { fullName = name, phone = "0532 111 22 33", email, language = "Tr" } : null,
            treatmentTypeId = c.Exam, dentistId = c.Dentist, start, source = "Phone", informationNoticeConfirmed = true,
            explicitConsent = complaint is not null, complaintText = complaint, note,
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.ReadAs<JsonElement>()).GetProperty("appointment");
    }

    private static string NewEmail() => $"{TestApi.Unique("kvkk")}@example.com";

    private string DataRequestTokenFor(string email)
    {
        var mail = f.Emails.Sent.Last(m => m.Recipient == email && m.TextBody.Contains("/veri-silme"));
        return Uri.UnescapeDataString(Regex.Match(mail.TextBody, @"/veri-silme#t=([^\s""<]+)").Groups[1].Value);
    }

    private static HttpRequestMessage PatientRequest(HttpMethod method, string token)
    {
        var r = new HttpRequestMessage(method, "/api/v1/public/data-requests");
        r.Headers.Add("X-Appointment-Token", token);
        return r;
    }

    private T WithDb<T>(Func<AppDbContext, T> read)
    {
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.DisableTenantGuard();
        return read(db);
    }
    private void Db(Action<AppDbContext> write) => WithDb(db => { write(db); return 0; });

    private KvkkJob Job => f.Services.GetRequiredService<KvkkJob>();
    private async Task<Dictionary<string, int>> RunJob(Clinic c, bool dryRun = false, DateTime? now = null)
    {
        var run = await Job.RunAsync(JobTrigger.Manual, dryRun, null, CancellationToken.None, now, c.ClinicId);
        Assert.Equal(0, run.ErrorCount);
        return JsonSerializer.Deserialize<Dictionary<string, int>>(run.CountsJson)!;
    }

    private static async Task<JsonElement> Overview(Clinic c)
    {
        var res = await c.Admin.GetAsync("/api/v1/clinic/data-requests");
        Assert.True(res.StatusCode == HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return await res.ReadAs<JsonElement>();
    }

    // ------------------------------------------------------------------ talep akışı

    [Fact]
    public async Task Request_flow_link_idempotent_create_approve_cancels_future_without_cancel_email_and_sends_one_result()
    {
        var c = await Setup();
        var email = NewEmail();
        var a = await Book(c, At("10:00"), email, complaint: "Sol alt dişimde ağrı var", note: "Hasta kahve içiyor");
        var id = a.GetProperty("id").GetGuid();
        var patientId = a.GetProperty("patientId").GetGuid();

        // Her hasta e-postasının altında "Verilerimin silinmesini istiyorum" bağlantısı; randevuyu yönetemez.
        var booked = f.Emails.Sent.Last(m => m.Recipient == email);
        Assert.Contains("Verilerimin silinmesini istiyorum", booked.HtmlBody);
        var token = DataRequestTokenFor(email);
        var anon = _api.Anon();
        var manage = new HttpRequestMessage(HttpMethod.Get, "/api/v1/public/appointments/manage");
        manage.Headers.Add("X-Appointment-Token", token);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.SendAsync(manage)).StatusCode);
        var dr = WithDb(db => db.AppointmentAccessTokens.IgnoreQueryFilters().Single(t => t.TokenHash == Security.Hash(token)));
        Assert.Equal(AccessTokenPurpose.DataRequest, dr.Purpose);

        var head = await anon.SendAsync(PatientRequest(HttpMethod.Get, token));
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        var headJson = await head.Content.ReadAsStringAsync();
        Assert.Contains(c.Name, headJson);
        Assert.DoesNotContain("Silinecek", headJson); // hasta adı dönmez
        Assert.DoesNotContain(email, headJson);
        Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(headJson).RootElement.GetProperty("status").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.SendAsync(PatientRequest(HttpMethod.Get, "yanlis-belirtec"))).StatusCode);

        // Oluştur: "talebiniz alındı" e-postası; ikinci tıklama yeni talep açmaz, ikinci e-posta yok.
        var sentBefore = f.Emails.Sent.Count(m => m.Recipient == email);
        var created = await (await anon.SendAsync(PatientRequest(HttpMethod.Post, token))).ReadAs<JsonElement>();
        Assert.Equal("Received", created.GetProperty("status").GetString());
        Assert.Equal("Received", (await (await anon.SendAsync(PatientRequest(HttpMethod.Post, token))).ReadAs<JsonElement>()).GetProperty("status").GetString());
        var received = Assert.Single(f.Emails.Sent.Where(m => m.Recipient == email).Skip(sentBefore));
        Assert.StartsWith("Veri silme talebiniz alındı", received.Subject);
        Assert.DoesNotContain("/veri-silme", received.TextBody); // talep e-postalarında yeni silme bağlantısı yok
        Assert.Single(WithDb(db => db.DataSubjectRequests.IgnoreQueryFilters().Where(r => r.PatientId == patientId).ToList()));

        // Panel: yalnızca yönetici; talep kaç gündür bekliyor, gelecek randevular.
        var o = await Overview(c);
        Assert.Equal(1, o.GetProperty("openCount").GetInt32());
        var item = o.GetProperty("requests")[0];
        Assert.Equal(0, item.GetProperty("daysWaiting").GetInt32());
        Assert.Equal("Silinecek Hasta", item.GetProperty("patientName").GetString());
        Assert.Single(item.GetProperty("futureAppointments").EnumerateArray());
        var reqId = item.GetProperty("id").GetGuid();
        var version = item.GetProperty("version").GetGuid();

        var (_, rEmail, rPw) = await _api.CreateStaff(c.Admin, "Receptionist");
        var receptionist = await _api.As(rEmail, rPw);
        Assert.Equal(HttpStatusCode.Forbidden, (await receptionist.GetAsync("/api/v1/clinic/data-requests")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await receptionist.PostJson($"/api/v1/clinic/data-requests/{reqId}/approve", new { version })).StatusCode);
        var other = await Setup();
        Assert.Equal(0, (await Overview(other)).GetProperty("requests").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await other.Admin.PostJson($"/api/v1/clinic/data-requests/{reqId}/approve", new { version })).StatusCode);
        var stale = await c.Admin.PostJson($"/api/v1/clinic/data-requests/{reqId}/approve", new { version = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("dataRequest.stale", await stale.ErrorCode());

        // Onay: gelecek randevu "dataRequest.approved" ile iptal, ayrı iptal e-postası yok; tek "tamamlandı" e-postası.
        sentBefore = f.Emails.Sent.Count(m => m.Recipient == email);
        var approved = await c.Admin.PostJson($"/api/v1/clinic/data-requests/{reqId}/approve", new { version });
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var done = await approved.ReadAs<JsonElement>();
        Assert.Equal("Completed", done.GetProperty("status").GetString());
        Assert.Equal(1, done.GetProperty("cancelledAppointments").GetInt32());
        Assert.True(done.GetProperty("patientAnonymized").GetBoolean());
        Assert.False(string.IsNullOrEmpty(done.GetProperty("decidedByName").GetString()));
        var after = f.Emails.Sent.Where(m => m.Recipient == email).Skip(sentBefore).ToList();
        var completed = Assert.Single(after);
        Assert.StartsWith("Veri silme talebiniz tamamlandı", completed.Subject);
        Assert.Contains("ileri tarihli 1 randevunuz iptal edildi", completed.TextBody);
        Assert.Contains($"en geç {DataRetention.BackupRetentionDays} gün", completed.TextBody);

        var appt = WithDb(db => db.Appointments.IgnoreQueryFilters().Include(x => x.Patient).Single(x => x.Id == id));
        Assert.Equal(AppointmentStatus.Cancelled, appt.Status);
        Assert.Equal(DataRequestService.CancelReasonCode, appt.CancelReason);
        Assert.Null(appt.ComplaintText);
        Assert.True(appt.Patient!.IsAnonymized);
        Assert.Equal(PatientAnonymizer.AnonymousName, appt.Patient.FullName);
        Assert.Null(appt.Patient.Email);
        Assert.Null(appt.Patient.Phone);
        Assert.Empty(WithDb(db => db.AppointmentNotes.IgnoreQueryFilters().Where(n => n.AppointmentId == id).ToList()));
        // Saat boşaldı: aynı saate yeni randevu alınabilir.
        await Book(c, At("10:00"), NewEmail(), name: "Yeni Hasta");

        // Bağlantı artık geçersiz; ikinci karar 409; panelde "Anonim hasta".
        Assert.Equal(HttpStatusCode.NotFound, (await anon.SendAsync(PatientRequest(HttpMethod.Get, token))).StatusCode);
        var again = await c.Admin.PostJson($"/api/v1/clinic/data-requests/{reqId}/approve", new { version = done.GetProperty("version").GetGuid() });
        Assert.Equal("dataRequest.decided", await again.ErrorCode());
        Assert.Equal(PatientAnonymizer.AnonymousName, (await Overview(c)).GetProperty("requests")[0].GetProperty("patientName").GetString());
        var audit = WithDb(db => db.AuditLogs.Where(l => l.EntityId == reqId.ToString()).Select(l => l.Action).ToList());
        Assert.Contains("dataRequest.create", audit);
        Assert.Contains("dataRequest.approve", audit);
    }

    [Fact]
    public async Task Rejection_needs_a_reason_and_tells_the_patient_why_and_nothing_is_deleted()
    {
        var c = await Setup();
        var email = NewEmail();
        var a = await Book(c, At("11:00"), email, name: "Reddedilen Hasta");
        var anon = _api.Anon();
        Assert.Equal(HttpStatusCode.OK, (await anon.SendAsync(PatientRequest(HttpMethod.Post, DataRequestTokenFor(email)))).StatusCode);
        var item = (await Overview(c)).GetProperty("requests")[0];
        var url = $"/api/v1/clinic/data-requests/{item.GetProperty("id").GetGuid()}/reject";
        var version = item.GetProperty("version").GetGuid();

        var shortReason = await c.Admin.PostJson(url, new { version, reason = "kısa" });
        Assert.Equal(HttpStatusCode.BadRequest, shortReason.StatusCode);
        Assert.Equal("dataRequest.reasonTooShort", await shortReason.ErrorCode());
        Assert.Equal(HttpStatusCode.BadRequest, (await c.Admin.PostJson(url, new { version })).StatusCode);

        const string reason = "Devam eden tedaviniz nedeniyle kayıtları yasal süre boyunca saklamamız gerekiyor.";
        var res = await (await c.Admin.PostJson(url, new { version, reason })).ReadAs<JsonElement>();
        Assert.Equal("Rejected", res.GetProperty("status").GetString());
        Assert.Equal(reason, res.GetProperty("rejectionReason").GetString());
        var mail = f.Emails.Sent.Last(m => m.Recipient == email);
        Assert.StartsWith("Veri silme talebiniz hakkında", mail.Subject);
        Assert.Contains(reason, mail.TextBody);

        var p = WithDb(db => db.Patients.IgnoreQueryFilters().Single(x => x.Id == a.GetProperty("patientId").GetGuid()));
        Assert.False(p.IsAnonymized);
        Assert.Equal(email, p.Email);
        Assert.Equal(AppointmentStatus.Confirmed,
            WithDb(db => db.Appointments.IgnoreQueryFilters().Single(x => x.Id == a.GetProperty("id").GetGuid()).Status));
        // Reddedilen talepten sonra hasta yeniden talep oluşturabilir.
        var again = await (await anon.SendAsync(PatientRequest(HttpMethod.Post, DataRequestTokenFor(email)))).ReadAs<JsonElement>();
        Assert.Equal("Received", again.GetProperty("status").GetString());
    }

    // ------------------------------------------------------------------ envanter + istatistikler

    [Fact]
    public async Task Anonymization_covers_every_inventory_item_and_keeps_report_statistics_unchanged()
    {
        var c = await Setup();
        var email = NewEmail();
        var first = await Book(c, At("09:00"), email, complaint: "Diş etim hassas", note: "Not 1");
        var patientId = first.GetProperty("patientId").GetGuid();
        var ids = new List<Guid> { first.GetProperty("id").GetGuid() };
        foreach (var t in new[] { "10:00", "11:00", "12:00" })
            ids.Add((await Book(c, At(t), null, patientId: patientId, complaint: "Ağrı")).GetProperty("id").GetGuid());
        var otherEmail = NewEmail();
        var otherAppt = await Book(c, At("13:00"), otherEmail, name: "Kalan Hasta", complaint: "Kalan şikâyet");
        var otherPatient = otherAppt.GetProperty("patientId").GetGuid();
        var token = DataRequestTokenFor(email);

        // Randevuları geçmişe al ve sonuçlandır (geldi, geldi, gelmedi, iptal) + anket puanları ve yorumları + kişisel veri izleri.
        var shift = TimeSpan.FromDays(-28);
        var statuses = new[] { AppointmentStatus.Completed, AppointmentStatus.Completed, AppointmentStatus.NoShow, AppointmentStatus.Cancelled };
        Db(db =>
        {
            foreach (var a in db.Appointments.IgnoreQueryFilters().Where(a => a.ClinicId == c.ClinicId).ToList())
            {
                a.StartUtc += shift;
                a.EndUtc += shift;
                a.Status = a.Id == otherAppt.GetProperty("id").GetGuid() ? AppointmentStatus.Completed : statuses[ids.IndexOf(a.Id)];
                if (a.Status == AppointmentStatus.Cancelled) a.CancelReason = "patient.cancelled: işten çıkamıyorum, Ahmet Bey'e söyleyin";
            }
            db.AppointmentStatusHistory.Add(new AppointmentStatusHistory
            {
                ClinicId = c.ClinicId, AppointmentId = ids[3], FromStatus = AppointmentStatus.Confirmed, ToStatus = AppointmentStatus.Cancelled,
                Reason = "patient.cancelled: işten çıkamıyorum",
            });
            db.SatisfactionSurveys.Add(new SatisfactionSurvey { ClinicId = c.ClinicId, AppointmentId = ids[0], PatientId = patientId, DentistId = c.Dentist, Score = 5, Comment = "Çok ilgililerdi" });
            db.SatisfactionSurveys.Add(new SatisfactionSurvey { ClinicId = c.ClinicId, AppointmentId = ids[1], PatientId = patientId, DentistId = c.Dentist, Score = 3, Comment = "Bekledim" });
            db.SatisfactionSurveys.Add(new SatisfactionSurvey { ClinicId = c.ClinicId, AppointmentId = otherAppt.GetProperty("id").GetGuid(), PatientId = otherPatient, DentistId = c.Dentist, Score = 4, Comment = "Kalan yorum" });
            db.AuditLogs.Add(new AuditLog { ClinicId = c.ClinicId, Action = "patient.online.update", EntityType = nameof(Patient), EntityId = patientId.ToString(),
                Details = "{\"oldPhone\":\"0555 999 88 77\"}", IpAddress = "203.0.113.9" });
            db.AuditLogs.Add(new AuditLog { ClinicId = c.ClinicId, Action = "appointment.online.cancel", EntityType = nameof(Appointment), EntityId = ids[3].ToString(), IpAddress = "203.0.113.9" });
            db.EmailVerificationCodes.Add(new EmailVerificationCode { ClinicId = c.ClinicId, NormalizedEmail = email.ToLowerInvariant(), CodeHash = "x", ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5), IpAddress = "203.0.113.9" });
            db.EmailVerificationCodes.Add(new EmailVerificationCode { ClinicId = c.ClinicId, NormalizedEmail = otherEmail.ToLowerInvariant(), CodeHash = "y", ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5) });
            db.SaveChanges();
            db.ConsentRecords.IgnoreQueryFilters().Where(r => r.ClinicId == c.ClinicId).ExecuteUpdate(u => u.SetProperty(r => r.IpAddress, "203.0.113.9"));
        });
        var staffAuditBefore = WithDb(db => db.AuditLogs.Count(l => l.ClinicId == c.ClinicId && l.ActorUserId != null && l.IpAddress != null));
        var consentRowsBefore = WithDb(db => db.ConsentRecords.IgnoreQueryFilters().Count(r => r.PatientId == patientId));

        var from = Monday.AddDays(-28);
        var reportUrl = $"/api/v1/clinic/reports?from={from:yyyy-MM-dd}&to={from.AddDays(6):yyyy-MM-dd}";
        var before = JsonNode.Parse(await (await c.Admin.GetAsync(reportUrl)).Content.ReadAsStringAsync())!;

        var anon = _api.Anon();
        Assert.Equal(HttpStatusCode.OK, (await anon.SendAsync(PatientRequest(HttpMethod.Post, token))).StatusCode);
        var item = (await Overview(c)).GetProperty("requests")[0];
        Assert.Empty(item.GetProperty("futureAppointments").EnumerateArray());
        var done = await (await c.Admin.PostJson($"/api/v1/clinic/data-requests/{item.GetProperty("id").GetGuid()}/approve",
            new { version = item.GetProperty("version").GetGuid() })).ReadAs<JsonElement>();
        Assert.Equal(0, done.GetProperty("cancelledAppointments").GetInt32());
        Assert.Contains("İleri tarihli randevunuz yoktu", f.Emails.Sent.Last(m => m.Recipient == email).TextBody);

        // İstatistikler: randevu sayıları, iptal/gelmeme oranı, doluluk, dağılımlar ve anket ortalaması birebir aynı.
        var after = JsonNode.Parse(await (await c.Admin.GetAsync(reportUrl)).Content.ReadAsStringAsync())!;
        var beforeComments = before["survey"]!["comments"]!.AsArray().Select(x => x!["comment"]!.GetValue<string>()).ToList();
        var afterComments = after["survey"]!["comments"]!.AsArray().Select(x => x!["comment"]!.GetValue<string>()).ToList();
        Assert.Equal(3, beforeComments.Count);
        Assert.Equal(["Kalan yorum"], afterComments);
        before["survey"]!.AsObject().Remove("comments");
        after["survey"]!.AsObject().Remove("comments");
        Assert.Equal(before.ToJsonString(), after.ToJsonString());
        var totals = before["totals"]!;
        Assert.Equal((5, 3, 1, 1), (totals["total"]!.GetValue<int>(), totals["completed"]!.GetValue<int>(), totals["noShow"]!.GetValue<int>(),
            totals["cancelled"]!.GetValue<int>()));
        Assert.Equal(4.0, before["survey"]!["averageScore"]!.GetValue<double>());

        // Envanter (CLAUDE.md, 1–12):
        var p = WithDb(db => db.Patients.IgnoreQueryFilters().Single(x => x.Id == patientId));
        Assert.True(p.IsAnonymized);                                                                  // 1
        Assert.Equal((PatientAnonymizer.AnonymousName, (string?)null, (string?)null), (p.FullName, p.Phone, p.Email));
        var appts = WithDb(db => db.Appointments.IgnoreQueryFilters().Where(a => ids.Contains(a.Id)).ToList());
        Assert.Equal(4, appts.Count);                                                                 // 12: satırlar kalır
        Assert.All(appts, a => Assert.Null(a.ComplaintText));                                         // 2
        Assert.Equal(statuses, ids.Select(i => appts.Single(a => a.Id == i).Status).ToArray());       // 12: durumlar
        var surveys = WithDb(db => db.SatisfactionSurveys.IgnoreQueryFilters().Where(s => s.PatientId == patientId).ToList());
        Assert.Equal([3, 5], surveys.Select(s => s.Score).Order().ToArray());                         // 12: puan kalır
        Assert.All(surveys, s => Assert.Null(s.Comment));                                             // 3
        Assert.Empty(WithDb(db => db.AppointmentNotes.IgnoreQueryFilters().Where(n => ids.Contains(n.AppointmentId)).ToList())); // 4
        Assert.Equal("patient.cancelled", appts.Single(a => a.Id == ids[3]).CancelReason);            // 5: yalnızca kod
        Assert.All(WithDb(db => db.AppointmentStatusHistory.IgnoreQueryFilters().Where(h => ids.Contains(h.AppointmentId) && h.Reason != null).ToList()),
            h => Assert.Contains(h.Reason, PatientAnonymizer.ReasonCodes));
        Assert.All(WithDb(db => db.Notifications.IgnoreQueryFilters().Where(n => n.PatientId == patientId && n.Kind < NotificationKind.DataRequestReceived).ToList()),
            n => Assert.Equal("", n.Recipient));                                                     // 6
        var patientAudit = WithDb(db => db.AuditLogs.Single(l => l.Action == "patient.online.update" && l.EntityId == patientId.ToString()));
        Assert.DoesNotContain("0555", patientAudit.Details);                                         // 7
        Assert.Null(patientAudit.IpAddress);                                                          // 8
        Assert.Null(WithDb(db => db.AuditLogs.Single(l => l.Action == "appointment.online.cancel" && l.EntityId == ids[3].ToString())).IpAddress);
        Assert.Equal(staffAuditBefore, WithDb(db => db.AuditLogs.Count(l => l.ClinicId == c.ClinicId && l.ActorUserId != null && l.IpAddress != null)));
        var consents = WithDb(db => db.ConsentRecords.IgnoreQueryFilters().Where(r => r.PatientId == patientId).ToList());
        Assert.Equal(consentRowsBefore, consents.Count);                                              // 9: satır kalır
        Assert.All(consents, r => Assert.Null(r.IpAddress));
        Assert.Empty(WithDb(db => db.EmailVerificationCodes.IgnoreQueryFilters().Where(x => x.NormalizedEmail == email.ToLowerInvariant()).ToList())); // 10
        Assert.Empty(WithDb(db => db.AppointmentAccessTokens.IgnoreQueryFilters().Where(t => ids.Contains(t.AppointmentId)).ToList())); // 11
        var anonymizeAudit = WithDb(db => db.AuditLogs.Single(l => l.Action == "patient.anonymize" && l.EntityId == patientId.ToString()));
        Assert.Contains("dataRequest", anonymizeAudit.Details);

        // Diğer hasta etkilenmez.
        var kept = WithDb(db => db.Patients.IgnoreQueryFilters().Single(x => x.Id == otherPatient));
        Assert.Equal(("Kalan Hasta", otherEmail), (kept.FullName, kept.Email));
        Assert.Equal("Kalan şikâyet", WithDb(db => db.Appointments.IgnoreQueryFilters().Single(a => a.Id == otherAppt.GetProperty("id").GetGuid()).ComplaintText));
        Assert.Single(WithDb(db => db.EmailVerificationCodes.IgnoreQueryFilters().Where(x => x.NormalizedEmail == otherEmail.ToLowerInvariant()).ToList()));
        Assert.All(WithDb(db => db.ConsentRecords.IgnoreQueryFilters().Where(r => r.PatientId == otherPatient).ToList()), r => Assert.NotNull(r.IpAddress));
    }

    [Fact]
    public async Task Data_request_cancellations_are_reported_separately_and_not_counted_in_the_cancellation_rate()
    {
        var c = await Setup();
        var email = NewEmail();
        await Book(c, At("09:00", 1), email);
        var other = NewEmail();
        var kept = await Book(c, At("10:00", 1), other, name: "Kalan Hasta");
        var cancelledByPatient = await Book(c, At("11:00", 1), null, patientId: kept.GetProperty("patientId").GetGuid());
        Db(db =>
        {
            var a = db.Appointments.IgnoreQueryFilters().Single(x => x.Id == cancelledByPatient.GetProperty("id").GetGuid());
            a.Status = AppointmentStatus.Cancelled;
            a.CancelReason = "patient.cancelled";
            db.SaveChanges();
        });
        var day = Monday.AddDays(1);
        var url = $"/api/v1/clinic/reports?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}";
        var before = (await (await c.Admin.GetAsync(url)).ReadAs<JsonElement>()).GetProperty("totals");
        Assert.Equal((3, 1, 0), (before.GetProperty("total").GetInt32(), before.GetProperty("cancelled").GetInt32(),
            before.GetProperty("dataRequestCancelled").GetInt32()));

        Assert.Equal(HttpStatusCode.OK, (await _api.Anon().SendAsync(PatientRequest(HttpMethod.Post, DataRequestTokenFor(email)))).StatusCode);
        var item = (await Overview(c)).GetProperty("requests")[0];
        var done = await (await c.Admin.PostJson($"/api/v1/clinic/data-requests/{item.GetProperty("id").GetGuid()}/approve",
            new { version = item.GetProperty("version").GetGuid() })).ReadAs<JsonElement>();
        Assert.Equal(1, done.GetProperty("cancelledAppointments").GetInt32());

        // Sistemin "veri silme talebi" ile iptal ettiği randevu ayrı satırda; iptal sayısına ve oranına (pay ve payda) girmez.
        var report = await (await c.Admin.GetAsync(url)).ReadAs<JsonElement>();
        var t = report.GetProperty("totals");
        Assert.Equal((3, 1, 1), (t.GetProperty("total").GetInt32(), t.GetProperty("cancelled").GetInt32(), t.GetProperty("dataRequestCancelled").GetInt32()));
        Assert.Equal(0.5, t.GetProperty("cancellationRate").GetDouble(), 3); // 1 hasta iptali / (3 − 1)
        Assert.Equal(1, report.GetProperty("daily")[0].GetProperty("cancelled").GetInt32());
        Assert.Equal(1, report.GetProperty("dentists").EnumerateArray().Sum(d => d.GetProperty("cancelled").GetInt32()));
    }

    // ------------------------------------------------------------------ saklama süresi

    [Fact]
    public async Task Retention_anonymizes_only_after_a_30_day_notice_and_a_new_appointment_clears_the_notice()
    {
        var c = await Setup(retentionMonths: 12);
        var now = DateTime.UtcNow;
        var oldEmail = NewEmail();
        var oldA = await Book(c, At("09:00"), oldEmail, name: "Eski Hasta");
        var backB = await Book(c, At("10:00"), NewEmail(), name: "Geri Gelen Hasta");
        var fresh = await Book(c, At("11:00"), NewEmail(), name: "Yeni Hasta");
        var oldId = oldA.GetProperty("patientId").GetGuid();
        var backId = backB.GetProperty("patientId").GetGuid();
        // Son randevu 12 ay − 10 gün önce → süre 10 gün sonra doluyor.
        var last = now.AddMonths(-12).AddDays(10);
        Db(db =>
        {
            foreach (var a in db.Appointments.IgnoreQueryFilters().Where(a => a.ClinicId == c.ClinicId && a.PatientId != fresh.GetProperty("patientId").GetGuid()).ToList())
            {
                var d = a.EndUtc - a.StartUtc;
                a.StartUtc = last;
                a.EndUtc = last + d;
                a.Status = AppointmentStatus.Completed;
            }
            db.SaveChanges();
        });
        // Açık silme talebi de varsa saklama süresiyle tamamlanır.
        Assert.Equal(HttpStatusCode.OK, (await _api.Anon().SendAsync(PatientRequest(HttpMethod.Post, DataRequestTokenFor(oldEmail)))).StatusCode);

        // Panel: 30 gün içinde dolacak hastalar listede, henüz duyurulmadı (en erken: bugünden 30 gün sonra).
        var o = await Overview(c);
        var upcoming = o.GetProperty("retentionUpcoming").EnumerateArray().ToList();
        Assert.Equal(new[] { backId, oldId }.Order(), upcoming.Select(x => x.GetProperty("patientId").GetGuid()).Order());
        Assert.All(upcoming, x => Assert.True(x.GetProperty("anonymizeOnOrAfterUtc").GetDateTime() >= now.AddDays(29)));
        Assert.All(upcoming, x => Assert.False(x.GetProperty("noticeRecorded").GetBoolean()));
        Assert.Equal(2, (await (await c.Admin.GetAsync("/api/v1/clinic/dashboard")).ReadAs<JsonElement>()).GetProperty("retentionUpcoming").GetInt32());
        Assert.Equal(1, (await (await c.Admin.GetAsync("/api/v1/clinic/dashboard")).ReadAs<JsonElement>()).GetProperty("openDataRequests").GetInt32());

        // Kuru çalıştırma: sayar, değiştirmez.
        var dry = await RunJob(c, dryRun: true, now);
        Assert.Equal(2, dry["retentionNotices"]);
        Assert.Null(WithDb(db => db.Patients.IgnoreQueryFilters().Single(p => p.Id == oldId).RetentionNoticeAtUtc));

        // Gece işi duyuruyu kaydeder.
        Assert.Equal(2, (await RunJob(c, now: now))["retentionNotices"]);
        Assert.Equal(now, WithDb(db => db.Patients.IgnoreQueryFilters().Single(p => p.Id == oldId).RetentionNoticeAtUtc));
        Assert.All((await Overview(c)).GetProperty("retentionUpcoming").EnumerateArray(), x => Assert.True(x.GetProperty("noticeRecorded").GetBoolean()));

        // Geri gelen hasta yeni randevu alır → duyuru kalkar.
        await Book(c, At("14:00"), null, patientId: backId);
        Assert.Equal(1, (await RunJob(c, now: now.AddDays(1)))["retentionNoticesCleared"]);
        Assert.Null(WithDb(db => db.Patients.IgnoreQueryFilters().Single(p => p.Id == backId).RetentionNoticeAtUtc));

        // Süre doldu ama duyurunun üzerinden 30 gün geçmedi → anonimleştirme yok.
        var r = await RunJob(c, now: now.AddDays(11));
        Assert.Equal(0, r["retentionAnonymized"]);
        Assert.False(WithDb(db => db.Patients.IgnoreQueryFilters().Single(p => p.Id == oldId).IsAnonymized));

        // Duyurudan 30 gün sonra → anonimleştirilir; açık talep tamamlanır, hastaya sonuç e-postası.
        r = await RunJob(c, now: now.AddDays(30).AddMinutes(1));
        Assert.Equal(1, r["retentionAnonymized"]);
        var p = WithDb(db => db.Patients.IgnoreQueryFilters().Single(x => x.Id == oldId));
        Assert.True(p.IsAnonymized);
        Assert.Equal(DataRequestStatus.Completed, WithDb(db => db.DataSubjectRequests.IgnoreQueryFilters().Single(x => x.PatientId == oldId).Status));
        Assert.StartsWith("Veri silme talebiniz tamamlandı", f.Emails.Sent.Last(m => m.Recipient == oldEmail).Subject);
        Assert.Contains("retention", WithDb(db => db.AuditLogs.Single(l => l.Action == "patient.anonymize" && l.EntityId == oldId.ToString())).Details);
        Assert.False(WithDb(db => db.Patients.IgnoreQueryFilters().Single(x => x.Id == backId).IsAnonymized));
        Assert.False(WithDb(db => db.Patients.IgnoreQueryFilters().Single(x => x.Id == fresh.GetProperty("patientId").GetGuid()).IsAnonymized));
    }

    // ------------------------------------------------------------------ hatırlatmalar

    [Fact]
    public async Task Open_request_reminds_the_admin_on_day_7_and_super_admin_on_day_20_once_without_patient_details()
    {
        var c = await Setup();
        var email = NewEmail();
        await Book(c, At("15:00"), email, name: "Bekleyen Hasta");
        Assert.Equal(HttpStatusCode.OK, (await _api.Anon().SendAsync(PatientRequest(HttpMethod.Post, DataRequestTokenFor(email)))).StatusCode);
        var now = DateTime.UtcNow;

        Assert.Equal((0, 0), Pair(await RunJob(c, now: now.AddDays(6))));
        Assert.Equal((1, 0), Pair(await RunJob(c, dryRun: true, now: now.AddDays(7).AddMinutes(1))));
        Assert.DoesNotContain(f.Emails.Sent, m => m.Recipient == c.AdminEmail && m.Subject.StartsWith("Bekleyen veri silme talebi"));
        Assert.Equal((1, 0), Pair(await RunJob(c, now: now.AddDays(7).AddMinutes(1))));
        var reminder = f.Emails.Sent.Last(m => m.Recipient == c.AdminEmail);
        Assert.StartsWith("Bekleyen veri silme talebi", reminder.Subject);
        Assert.Contains("/panel/data-requests", reminder.TextBody);
        Assert.DoesNotContain("Bekleyen Hasta", reminder.TextBody);
        Assert.DoesNotContain(email, reminder.TextBody);
        Assert.Equal((0, 0), Pair(await RunJob(c, now: now.AddDays(8)))); // talep başına bir kez

        Assert.Equal((0, 1), Pair(await RunJob(c, now: now.AddDays(20).AddMinutes(1))));
        var notice = f.Emails.Sent.Last(m => m.Recipient == PlanMiFactory.SuperAdminEmail);
        Assert.Contains(c.Name, notice.Subject);
        Assert.DoesNotContain("Bekleyen Hasta", notice.TextBody);
        Assert.Equal((0, 0), Pair(await RunJob(c, now: now.AddDays(25))));
        // Otomatik silme yok.
        Assert.False(WithDb(db => db.Patients.IgnoreQueryFilters().Single(p => p.Email == email).IsAnonymized));
        Assert.Equal(DataRequestStatus.Received.ToString(), (await Overview(c)).GetProperty("requests")[0].GetProperty("status").GetString());
        static (int, int) Pair(Dictionary<string, int> r) => (r["adminReminders"], r["superAdminNotices"]);
    }

    // ------------------------------------------------------------------ temizlikler + kuru çalıştırma

    [Fact]
    public async Task Nightly_purges_follow_their_periods_and_dry_run_changes_nothing()
    {
        var c = await Setup();
        var email = NewEmail();
        var oldA = await Book(c, At("09:00"), email, complaint: "Eski şikâyet");
        var newA = await Book(c, At("10:00"), null, patientId: oldA.GetProperty("patientId").GetGuid(), complaint: "Yeni şikâyet");
        var oldId = oldA.GetProperty("id").GetGuid();
        var newId = newA.GetProperty("id").GetGuid();
        var now = DateTime.UtcNow;
        Db(db =>
        {
            var o = db.Appointments.IgnoreQueryFilters().Single(a => a.Id == oldId);
            var d = o.EndUtc - o.StartUtc;
            o.StartUtc = now.AddDays(-366);
            o.EndUtc = o.StartUtc + d;
            o.Status = AppointmentStatus.Completed;
            db.SatisfactionSurveys.Add(new SatisfactionSurvey { ClinicId = c.ClinicId, AppointmentId = oldId, PatientId = o.PatientId, DentistId = c.Dentist, Score = 4, Comment = "Eski yorum" });
            db.EmailVerificationCodes.Add(new EmailVerificationCode { ClinicId = c.ClinicId, NormalizedEmail = "eski@example.com", CodeHash = "a", ExpiresAtUtc = now.AddDays(-2) });
            db.EmailVerificationCodes.Add(new EmailVerificationCode { ClinicId = c.ClinicId, NormalizedEmail = "yeni@example.com", CodeHash = "b", ExpiresAtUtc = now.AddHours(-1) });
            db.SaveChanges();
            db.Notifications.IgnoreQueryFilters().Where(n => n.AppointmentId == oldId).ExecuteUpdate(u => u.SetProperty(n => n.SentAtUtc, now.AddDays(-31)));
            db.AppointmentAccessTokens.IgnoreQueryFilters().Where(t => t.AppointmentId == oldId && t.Purpose == AccessTokenPurpose.Manage)
                .ExecuteUpdate(u => u.SetProperty(t => t.ExpiresAtUtc, now.AddDays(-31)));
        });
        string Snapshot() => WithDb(db => JsonSerializer.Serialize(new
        {
            complaints = db.Appointments.IgnoreQueryFilters().Where(a => a.ClinicId == c.ClinicId).OrderBy(a => a.StartUtc).Select(a => a.ComplaintText).ToList(),
            comments = db.SatisfactionSurveys.IgnoreQueryFilters().Where(s => s.ClinicId == c.ClinicId).Select(s => s.Comment).ToList(),
            recipients = db.Notifications.IgnoreQueryFilters().Where(n => n.ClinicId == c.ClinicId).OrderBy(n => n.CreatedAtUtc).Select(n => n.Recipient).ToList(),
            codes = db.EmailVerificationCodes.IgnoreQueryFilters().Count(x => x.ClinicId == c.ClinicId),
            tokens = db.AppointmentAccessTokens.IgnoreQueryFilters().Count(x => x.ClinicId == c.ClinicId),
            patients = db.Patients.IgnoreQueryFilters().Where(p => p.ClinicId == c.ClinicId).Select(p => new { p.FullName, p.RetentionNoticeAtUtc }).ToList(),
        }));

        var before = Snapshot();
        var dry = await RunJob(c, dryRun: true, now);
        Assert.Equal(before, Snapshot());
        var run = await RunJob(c, now: now);
        Assert.Equal(dry, run); // kuru çalıştırma aynı sayıları raporlar
        Assert.Equal((1, 1, 1, 1), (run["complaintsPurged"], run["surveyCommentsPurged"], run["verificationCodesDeleted"], run["accessTokensDeleted"]));
        Assert.True(run["recipientsPurged"] >= 1);

        Assert.Null(WithDb(db => db.Appointments.IgnoreQueryFilters().Single(a => a.Id == oldId).ComplaintText));
        Assert.Equal("Yeni şikâyet", WithDb(db => db.Appointments.IgnoreQueryFilters().Single(a => a.Id == newId).ComplaintText));
        var survey = WithDb(db => db.SatisfactionSurveys.IgnoreQueryFilters().Single(s => s.AppointmentId == oldId));
        Assert.Equal((4, (string?)null), (survey.Score, survey.Comment));
        Assert.All(WithDb(db => db.Notifications.IgnoreQueryFilters().Where(n => n.AppointmentId == oldId).ToList()), n => Assert.Equal("", n.Recipient));
        Assert.Contains(WithDb(db => db.Notifications.IgnoreQueryFilters().Where(n => n.AppointmentId == newId).ToList()), n => n.Recipient == email);
        Assert.Equal(["yeni@example.com"], WithDb(db => db.EmailVerificationCodes.IgnoreQueryFilters().Where(x => x.ClinicId == c.ClinicId).Select(x => x.NormalizedEmail).ToList()));
        Assert.Empty(WithDb(db => db.AppointmentAccessTokens.IgnoreQueryFilters().Where(t => t.AppointmentId == oldId && t.Purpose == AccessTokenPurpose.Manage).ToList()));
        Assert.Equal(0, (await RunJob(c, now: now))["complaintsPurged"]);
        // Dönem raporu: kayıtlar ve sayılar kalır.
        Assert.Equal(2, WithDb(db => db.Appointments.IgnoreQueryFilters().Count(a => a.ClinicId == c.ClinicId)));
    }

    [Fact]
    public async Task Super_admin_sees_recent_runs_can_dry_run_and_manual_run_is_development_only()
    {
        var sa = await _api.AsSuperAdmin();
        var dry = await sa.PostAsync("/api/v1/admin/jobs/kvkk/dry-run", null);
        Assert.Equal(HttpStatusCode.OK, dry.StatusCode);
        var run = await dry.ReadAs<JsonElement>();
        Assert.True(run.GetProperty("dryRun").GetBoolean());
        Assert.Equal("Manual", run.GetProperty("trigger").GetString());
        Assert.All(KvkkJob.CountKeys, k => Assert.True(run.GetProperty("counts").TryGetProperty(k, out _)));
        var runs = await (await sa.GetAsync("/api/v1/admin/jobs/runs")).ReadAs<JsonElement>();
        Assert.Contains(runs.GetProperty("runs").EnumerateArray(), r => r.GetProperty("id").GetGuid() == run.GetProperty("id").GetGuid());
        Assert.False(runs.GetProperty("manualRunAllowed").GetBoolean()); // Testing ortamı
        var real = await sa.PostAsync("/api/v1/admin/jobs/kvkk/run", null);
        Assert.Equal(HttpStatusCode.Forbidden, real.StatusCode);
        Assert.Equal("jobs.manualRunDisabled", await real.ErrorCode());
        Assert.Contains("admin.kvkkJob.dryRun", WithDb(db => db.AuditLogs.Where(l => l.EntityId == run.GetProperty("id").GetGuid().ToString()).Select(l => l.Action).ToList()));

        var c = await Setup();
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Admin.GetAsync("/api/v1/admin/jobs/runs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Admin.PostAsync("/api/v1/admin/jobs/kvkk/dry-run", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.Anon().GetAsync("/api/v1/admin/jobs/runs")).StatusCode);
    }
}
