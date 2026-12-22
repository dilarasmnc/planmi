using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Common;
using PlanMi.Application.Emails;
using PlanMi.Application.Notifications;
using PlanMi.Application.Privacy;
using PlanMi.Application.Scheduling;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Jobs.Privacy;

/// <summary>
/// KVKK gece işi (4.3; her gece 03:00 Europe/Istanbul). CLAUDE.md → "Kişisel veri envanteri" tablosunun periyodik sütunu ve silme
/// talebi hatırlatmaları. <c>dryRun</c>: hiçbir şey değiştirmez, e-posta göndermez; yalnızca kalem başına "ne yapılacaktı" sayısı.
/// Her çalıştırma <see cref="JobRun"/> olarak kaydedilir (süper admin panelinde son çalıştırmalar). Bir klinikte/adımda hata diğerlerini
/// durdurmaz; hata yalnızca adım + tür olarak yazılır (kişisel veri yok).
/// </summary>
public sealed class KvkkJob(IServiceScopeFactory scopes, IClock clock, IOptions<AppOptions> app, ILogger<KvkkJob> log)
{
    public const string JobName = "kvkk";

    /// <summary>Kalem adları (sayılar bu anahtarlarla; panel çevirisi <c>jobs.count.*</c>).</summary>
    public static readonly string[] CountKeys =
    [
        "retentionNotices", "retentionNoticesCleared", "retentionAnonymized", "complaintsPurged", "surveyCommentsPurged",
        "recipientsPurged", "verificationCodesDeleted", "accessTokensDeleted", "adminReminders", "superAdminNotices",
    ];

    /// <param name="onlyClinicId">Yalnızca bu klinik (testler; boşsa tüm klinikler). Her adım klinik koşuluyla çalışır.</param>
    public async Task<JobRun> RunAsync(JobTrigger trigger, bool dryRun, Guid? startedBy, CancellationToken ct, DateTime? nowOverride = null,
        Guid? onlyClinicId = null)
    {
        var startedAt = clock.UtcNow;
        var now = nowOverride ?? startedAt;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        db.DisableTenantGuard();
        var counts = CountKeys.ToDictionary(k => k, _ => 0);
        var errors = new List<string>();

        async Task Step(string name, Func<Task> action)
        {
            try { await action(); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                db.ClearTracking();
                errors.Add($"{name}:{SafeLog.Describe(ex)}");
                log.LogError("KVKK job step {Step} failed: {Error}", name, SafeLog.Describe(ex));
            }
        }

        var clinics = await db.Clinics.AsNoTracking().Where(c => onlyClinicId == null || c.Id == onlyClinicId)
            .Select(c => new { c.Id, c.Name, c.TimeZoneId, c.PatientDataRetentionMonths, c.ComplaintRetentionDays }).ToListAsync(ct);
        foreach (var c in clinics)
        {
            await Step($"retention[{c.Id:N}]", async () =>
            {
                var r = await RetentionAsync(scope.ServiceProvider, db, c.Id, c.PatientDataRetentionMonths, now, startedAt, dryRun, ct);
                counts["retentionNotices"] += r.Notices;
                counts["retentionNoticesCleared"] += r.Cleared;
                counts["retentionAnonymized"] += r.Anonymized;
            });
            await Step($"complaints[{c.Id:N}]", async () =>
            {
                var cutoff = now.AddDays(-c.ComplaintRetentionDays);
                var appts = db.Appointments.IgnoreQueryFilters().Where(a => a.ClinicId == c.Id && a.ComplaintText != null && a.StartUtc <= cutoff);
                counts["complaintsPurged"] += dryRun ? await appts.CountAsync(ct)
                    : await appts.ExecuteUpdateAsync(u => u.SetProperty(a => a.ComplaintText, (string?)null), ct);
                var surveys = db.SatisfactionSurveys.IgnoreQueryFilters().Where(s => s.ClinicId == c.Id && s.Comment != null
                    && db.Appointments.IgnoreQueryFilters().Any(a => a.Id == s.AppointmentId && a.StartUtc <= cutoff));
                counts["surveyCommentsPurged"] += dryRun ? await surveys.CountAsync(ct)
                    : await surveys.ExecuteUpdateAsync(u => u.SetProperty(s => s.Comment, (string?)null), ct);
            });
            await Step($"requests[{c.Id:N}]", async () =>
            {
                var tz = TimeZoneInfo.FindSystemTimeZoneById(c.TimeZoneId);
                var (admins, supers) = await RequestRemindersAsync(scope.ServiceProvider, db, c.Id, c.Name, tz, now, dryRun, ct);
                counts["adminReminders"] += admins;
                counts["superAdminNotices"] += supers;
            });
            await Step($"recipients[{c.Id:N}]", async () =>
            {
                var cutoff = now.AddDays(-DataRetention.NotificationRecipientDays);
                var q = db.Notifications.IgnoreQueryFilters().Where(n => n.ClinicId == c.Id && n.Recipient != ""
                    && (n.Status == NotificationStatus.Sent || n.Status == NotificationStatus.Failed || n.Status == NotificationStatus.Skipped)
                    && (n.SentAtUtc ?? n.DueAtUtc) <= cutoff);
                counts["recipientsPurged"] += dryRun ? await q.CountAsync(ct) : await q.ExecuteUpdateAsync(u => u.SetProperty(n => n.Recipient, ""), ct);
            });
            await Step($"verificationCodes[{c.Id:N}]", async () =>
            {
                var cutoff = now.AddDays(-DataRetention.VerificationCodeDays);
                var q = db.EmailVerificationCodes.IgnoreQueryFilters().Where(x => x.ClinicId == c.Id && x.ExpiresAtUtc <= cutoff);
                counts["verificationCodesDeleted"] += dryRun ? await q.CountAsync(ct) : await q.ExecuteDeleteAsync(ct);
            });
            await Step($"accessTokens[{c.Id:N}]", async () =>
            {
                var cutoff = now.AddDays(-DataRetention.AccessTokenDays);
                var q = db.AppointmentAccessTokens.IgnoreQueryFilters().Where(x => x.ClinicId == c.Id && x.ExpiresAtUtc <= cutoff);
                counts["accessTokensDeleted"] += dryRun ? await q.CountAsync(ct) : await q.ExecuteDeleteAsync(ct);
            });
        }

        db.ClearTracking();
        var run = new JobRun
        {
            Job = JobName, DryRun = dryRun, Trigger = trigger, StartedByUserId = startedBy, CreatedAtUtc = startedAt, FinishedAtUtc = clock.UtcNow,
            CountsJson = JsonSerializer.Serialize(counts), ErrorCount = errors.Count,
            Errors = errors.Count == 0 ? null : Truncate(string.Join(" | ", errors), 2000),
        };
        db.JobRuns.Add(run);
        await db.SaveChangesAsync(ct);
        log.LogInformation("KVKK job ({Mode}) finished: {Counts}; {Errors} error(s).", dryRun ? "dry run" : "run", run.CountsJson, errors.Count);
        return run;
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

    private sealed record RetentionResult(int Notices, int Cleared, int Anonymized);

    /// <summary>
    /// Saklama süresi: 30 gün içinde dolacak hastalar duyurulur (<c>RetentionNoticeAtUtc</c>), yeni randevusu gelen hastanın duyurusu kalkar,
    /// süresi dolmuş ve duyurusunun üzerinden 30 gün geçmiş hasta anonimleştirilir. Hastanın açık silme talebi varsa tamamlanmış sayılır.
    /// </summary>
    private static async Task<RetentionResult> RetentionAsync(IServiceProvider sp, IAppDbContext db, Guid clinicId, int months, DateTime now,
        DateTime sendAt, bool dryRun, CancellationToken ct)
    {
        var candidates = await DataRequestService.RetentionCandidatesAsync(db, clinicId, months, now, ct);
        var candidateIds = candidates.Select(x => x.PatientId).ToList();

        var toNotice = candidates.Where(x => x.NoticeAtUtc is null).Select(x => x.PatientId).ToList();
        var stale = db.Patients.IgnoreQueryFilters()
            .Where(p => p.ClinicId == clinicId && !p.IsAnonymized && p.RetentionNoticeAtUtc != null && !candidateIds.Contains(p.Id));
        var noticeCutoff = now.AddDays(-DataRetention.RetentionNoticeDays);
        var due = candidates.Where(x => x.DueUtc <= now && x.NoticeAtUtc is { } n && n <= noticeCutoff).Select(x => x.PatientId).ToList();
        if (dryRun) return new RetentionResult(toNotice.Count, await stale.CountAsync(ct), due.Count);

        var cleared = await stale.ExecuteUpdateAsync(u => u.SetProperty(p => p.RetentionNoticeAtUtc, (DateTime?)null), ct);
        if (toNotice.Count > 0)
            await db.Patients.IgnoreQueryFilters().Where(p => p.ClinicId == clinicId && toNotice.Contains(p.Id))
                .ExecuteUpdateAsync(u => u.SetProperty(p => p.RetentionNoticeAtUtc, now), ct);

        var anonymizer = sp.GetRequiredService<PatientAnonymizer>();
        var outbox = sp.GetRequiredService<NotificationOutbox>();
        foreach (var patientId in due)
        {
            await db.InBookingTransactionAsync(clinicId, async tc =>
            {
                // Hastanın açık silme talebi varsa saklama süresiyle tamamlanmış olur; sonuç e-postası alıcısı anonimleştirmeden önce yazılır.
                var email = await db.Patients.IgnoreQueryFilters().Where(p => p.Id == patientId).Select(p => p.Email).FirstAsync(tc);
                var open = await db.DataSubjectRequests.IgnoreQueryFilters()
                    .Where(r => r.ClinicId == clinicId && r.PatientId == patientId && r.Status == DataRequestStatus.Received).ToListAsync(tc);
                foreach (var r in open)
                {
                    r.Status = DataRequestStatus.Completed;
                    r.CompletedAtUtc = now;
                    r.Version = Guid.NewGuid();
                    if (!string.IsNullOrWhiteSpace(email))
                        outbox.EnqueueDataRequest(r, NotificationKind.DataRequestCompleted, email!, r.Language, sendAt);
                }
                await db.SaveChangesAsync(tc);
                await anonymizer.AnonymizeAsync(clinicId, patientId, "retention", now, tc);
                return patientId;
            }, ct);
            db.ClearTracking();
        }
        await outbox.FlushAsync(ct);
        return new RetentionResult(toNotice.Count, cleared, due.Count);
    }

    /// <summary>7. gün yöneticilere, 20. gün süper adminlere (talep başına bir kez; e-posta gidince işaretlenir, gitmezse ertesi gece).</summary>
    private async Task<(int Admins, int Supers)> RequestRemindersAsync(IServiceProvider sp, IAppDbContext db, Guid clinicId, string clinicName,
        TimeZoneInfo tz, DateTime now, bool dryRun, CancellationToken ct)
    {
        var open = db.DataSubjectRequests.IgnoreQueryFilters().Where(r => r.ClinicId == clinicId && r.Status == DataRequestStatus.Received);
        var adminDue = await open.Where(r => r.AdminReminderSentAtUtc == null && r.CreatedAtUtc <= now.AddDays(-DataRetention.RequestAdminReminderDays))
            .ToListAsync(ct);
        var superDue = await open.Where(r => r.SuperAdminNotifiedAtUtc == null && r.CreatedAtUtc <= now.AddDays(-DataRetention.RequestSuperAdminNoticeDays))
            .ToListAsync(ct);
        if (dryRun) return (adminDue.Count, superDue.Count);

        var sender = sp.GetRequiredService<INotificationSender>();
        var web = app.Value.PublicWebUrl.TrimEnd('/');
        if (adminDue.Count > 0)
        {
            var admins = await db.Users.IgnoreQueryFilters()
                .Where(u => u.ClinicId == clinicId && u.Role == UserRole.ClinicAdmin && u.IsActive).ToListAsync(ct);
            var dates = adminDue.Select(r => r.CreatedAtUtc).OrderBy(d => d).ToList();
            foreach (var u in admins)
                await sender.SendAsync(PrivacyEmails.AdminReminder(u.Email, u.FullName, clinicName, dates, tz, $"{web}/panel/data-requests",
                    u.PreferredLanguage), ct);
            foreach (var r in adminDue) r.AdminReminderSentAtUtc = now;
            await db.SaveChangesAsync(ct);
        }
        if (superDue.Count > 0)
        {
            var supers = await db.Users.IgnoreQueryFilters().Where(u => u.Role == UserRole.SuperAdmin && u.IsActive).ToListAsync(ct);
            var dates = superDue.Select(r => r.CreatedAtUtc).OrderBy(d => d).ToList();
            foreach (var u in supers) await sender.SendAsync(PrivacyEmails.SuperAdminNotice(u.Email, u.FullName, clinicName, dates, tz), ct);
            foreach (var r in superDue) r.SuperAdminNotifiedAtUtc = now;
            await db.SaveChangesAsync(ct);
        }
        return (adminDue.Count, superDue.Count);
    }
}
