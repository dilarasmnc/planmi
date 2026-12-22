using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Booking;
using PlanMi.Application.Common;
using PlanMi.Application.Emails;
using PlanMi.Application.Notifications;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Jobs.Notifications;

/// <summary>
/// Kuyruktaki bildirimleri gönderir. Her çalıştırma kendi DI kapsamında (ayrı DbContext; isteğin değişiklik izleyicisine
/// dokunmaz) ve platform işi olarak çalışır: sorgular tenant filtresi yerine açık kimliklerle yapılır.
/// <list type="bullet">
/// <item>Satır önce atomik olarak "işleniyor"a alınır (aynı satırı iki çalıştırma göndermez; çöken çalıştırmanın kilidi 5 dk sonra düşer).</item>
/// <item>İçerik gönderim anında randevunun güncel hâlinden üretilir; artık geçerli değilse (iptal, taşındı, geçmiş) Skipped.</item>
/// <item>Geçici hata (sağlayıcıya ulaşılamadı, 4xx, kota): deneme sayılmaz, 30 dk sonra; 48 saat içinde gidemezse Failed.</item>
/// <item>Kalıcı hata: en fazla 3 deneme (15 dk, 2 saat arayla), sonra Failed.</item>
/// <item>Gece kuralı (<see cref="QuietHours"/>): zamanlanmış hasta e-postaları 21:00–10:00 (klinik saati) arasında 10:00'a ertelenir.</item>
/// <item>Günlük sınır (<see cref="EmailDeliveryOptions"/>): dolarsa kalanlar ertesi UTC gününe ertelenir; randevu işlemleri etkilenmez.</item>
/// </list>
/// </summary>
public sealed class NotificationDispatcher(IServiceScopeFactory scopes, IClock clock, IOptions<EmailDeliveryOptions> limits,
    IOptions<AppOptions> app, ILogger<NotificationDispatcher> log) : INotificationDispatcher
{
    public const int MaxAttempts = 3;
    public const int BatchSize = 100;
    public static readonly TimeSpan Lock = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan TransientRetry = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromHours(48);

    public Task<int> DispatchAsync(IReadOnlyCollection<Guid>? onlyIds, CancellationToken ct) => DispatchAsync(onlyIds, clock.UtcNow, ct);

    public async Task<int> DispatchAsync(IReadOnlyCollection<Guid>? onlyIds, DateTime now, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        db.DisableTenantGuard();
        var sender = scope.ServiceProvider.GetRequiredService<INotificationSender>();
        var usage = scope.ServiceProvider.GetRequiredService<IEmailUsage>();

        var q = Ready(db, now);
        if (onlyIds is not null) q = q.Where(n => onlyIds.Contains(n.Id));
        var ids = await q.OrderBy(n => n.DueAtUtc).Select(n => n.Id).Take(BatchSize).ToListAsync(ct);
        if (ids.Count == 0) return 0;

        var limit = limits.Value.DailyLimit > 0 ? Math.Max(0, limits.Value.DailyLimit - limits.Value.ImmediateReserve) : int.MaxValue;
        var usedToday = limit == int.MaxValue ? 0 : await usage.SentTodayAsync(now, ct);
        var sent = 0;
        for (var i = 0; i < ids.Count; i++)
        {
            if (usedToday >= limit)
            {
                var rest = ids.Skip(i).ToList();
                var nextDay = now.Date.AddDays(1).AddMinutes(5);
                await db.Notifications.IgnoreQueryFilters()
                    .Where(n => rest.Contains(n.Id) && n.Status == NotificationStatus.Pending)
                    .ExecuteUpdateAsync(u => u.SetProperty(n => n.NextAttemptAtUtc, nextDay).SetProperty(n => n.LastError, "quota.daily"), ct);
                log.LogWarning("Daily email limit reached; {Count} notification(s) deferred to the next day.", rest.Count);
                break;
            }
            var id = ids[i];
            var claimed = await Ready(db, now).Where(n => n.Id == id).ExecuteUpdateAsync(u => u
                .SetProperty(n => n.Status, NotificationStatus.Processing)
                .SetProperty(n => n.LockedUntilUtc, now + Lock), ct);
            if (claimed == 0) continue; // başka bir çalıştırma aldı

            var n = await db.Notifications.IgnoreQueryFilters().FirstAsync(x => x.Id == id, ct);
            if (QuietHours.Applies(n.Kind) && await QuietUntilAsync(db, n, now, ct) is { } allowed)
            {
                // Gece kuralı: zamanlanmış hasta e-postası klinik saatiyle 21:00–10:00 arasında gitmez; deneme sayılmaz, 10:00'a ertelenir.
                n.Status = NotificationStatus.Pending;
                n.LockedUntilUtc = null;
                n.NextAttemptAtUtc = allowed;
                n.LastError = QuietHours.DeferredCode;
                await db.SaveChangesAsync(ct);
                continue;
            }
            var composed = await NotificationComposer.ComposeAsync(db, n, now, app.Value.PublicWebUrl, ct);
            n.LockedUntilUtc = null;
            if (composed.Message is not { } message)
            {
                n.Status = NotificationStatus.Skipped;
                n.LastError = composed.SkipReason;
                await db.SaveChangesAsync(ct);
                continue;
            }
            try
            {
                await sender.SendAsync(message, ct);
                n.Status = NotificationStatus.Sent;
                n.SentAtUtc = now;
                n.Attempts++;
                n.LastError = null;
                await db.SaveChangesAsync(ct); // yeni yönetim belirteci de burada kaydedilir
                await usage.RecordSentAsync(ct);
                usedToday++;
                sent++;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                if (composed.IssuedToken is { } token) db.AppointmentAccessTokens.Remove(token); // gitmeyen e-postanın belirteci kaydedilmez
                if (composed.DataRequestToken is { } dr) db.AppointmentAccessTokens.Remove(dr);
                var transient = ex is not NotificationDeliveryException d || d.Transient;
                n.LastError = ex is NotificationDeliveryException de ? de.Code : SafeLog.Describe(ex);
                if (transient)
                {
                    n.Status = now - n.DueAtUtc > GiveUpAfter ? NotificationStatus.Failed : NotificationStatus.Pending;
                    n.NextAttemptAtUtc = now + TransientRetry;
                }
                else
                {
                    n.Attempts++;
                    n.Status = n.Attempts >= MaxAttempts ? NotificationStatus.Failed : NotificationStatus.Pending;
                    n.NextAttemptAtUtc = now + (n.Attempts == 1 ? TimeSpan.FromMinutes(15) : TimeSpan.FromHours(2));
                }
                await db.SaveChangesAsync(ct);
                log.LogWarning("Notification {NotificationId} ({Kind}) not sent: {Error}; status {Status}.", n.Id, n.Kind, n.LastError, n.Status);
            }
        }
        return sent;
    }

    private static async Task<DateTime?> QuietUntilAsync(IAppDbContext db, Notification n, DateTime now, CancellationToken ct)
    {
        var tzId = await db.Clinics.IgnoreQueryFilters().Where(c => c.Id == n.ClinicId).Select(c => c.TimeZoneId).FirstOrDefaultAsync(ct);
        if (tzId is null) return null; // klinik yok: oluşturucu atlar
        var allowed = QuietHours.NextAllowedUtc(now, TimeZoneInfo.FindSystemTimeZoneById(tzId));
        return allowed > now ? allowed : null;
    }

    private static IQueryable<Notification> Ready(IAppDbContext db, DateTime now) =>
        db.Notifications.IgnoreQueryFilters().Where(n =>
            (n.Status == NotificationStatus.Pending && n.DueAtUtc <= now && (n.NextAttemptAtUtc == null || n.NextAttemptAtUtc <= now))
            || (n.Status == NotificationStatus.Processing && n.LockedUntilUtc < now));
}
