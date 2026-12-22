using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using PlanMi.Jobs.Notifications;

namespace PlanMi.Functions;

/// <summary>
/// Bildirimler: hatırlatmaları kuyruğa ekler ve bekleyenleri gönderir (CLAUDE.md → bildirim gönderimi). Zamanlama uygulama ayarından
/// (<c>NotificationsSchedule</c>, NCRONTAB, UTC): gerçek klinikte <c>0 */15 * * * *</c> (15 dakikada bir). Azure SQL ücretsiz teklifinde
/// veritabanı 15 dk boşta kalınca duraklar ve ayda 100.000 vCore saniyesi vardır; 15 dakikalık iş veritabanını hiç duraklatmaz ve kotayı
/// birkaç günde bitirir. Bu yüzden demoda günde iki kez (<c>0 5 7,15 * * *</c> = 10:05 ve 18:05 İstanbul; docs/azure-deploy.md).
/// Anlık e-postalar (kod, onay, değişiklik, iptal) bu işi beklemez, API'den hemen gider.
/// </summary>
public sealed class NotificationFunctions(NotificationJob job, ILogger<NotificationFunctions> log)
{
    [Function("Notifications")]
    public async Task Run([TimerTrigger("%NotificationsSchedule%")] TimerInfo timer, CancellationToken ct)
    {
        if (timer.IsPastDue) log.LogWarning("Notification timer is running late.");
        await job.RunAsync(ct);
    }
}
