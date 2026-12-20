using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using PlanMi.Jobs.Notifications;

namespace PlanMi.Functions;

/// <summary>Bildirimler: 15 dakikada bir hatırlatmaları kuyruğa ekler ve bekleyenleri gönderir (CLAUDE.md → bildirim gönderimi).</summary>
public sealed class NotificationFunctions(NotificationJob job, ILogger<NotificationFunctions> log)
{
    [Function("Notifications")]
    public async Task Run([TimerTrigger("0 */15 * * * *")] TimerInfo timer, CancellationToken ct)
    {
        if (timer.IsPastDue) log.LogWarning("Notification timer is running late.");
        await job.RunAsync(ct);
    }
}
