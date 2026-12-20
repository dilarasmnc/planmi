using PlanMi.Jobs.Notifications;

namespace PlanMi.Api.Infrastructure;

/// <summary>
/// Geliştirme/E2E kolaylığı: zamanlanmış bildirim işini API süreci içinde çalıştırır (<c>Jobs__InProcessIntervalSeconds</c>,
/// 0 = kapalı, varsayılan). Canlıda iş Azure Functions zamanlayıcısıyla (15 dk) çalışır; App Service F1'de API sürekli açık
/// kalmadığı için bu çalıştırıcıya güvenilmez. Aynı satırı iki çalıştırıcı göndermez (dispatcher satırı atomik olarak alır).
/// </summary>
public sealed class InProcessJobRunner(IServiceProvider sp, IConfiguration config, ILogger<InProcessJobRunner> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = config.GetValue("Jobs:InProcessIntervalSeconds", 0);
        if (seconds <= 0) return;
        log.LogInformation("In-process notification job every {Seconds} s.", seconds);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds));
        do
        {
            try { await sp.GetRequiredService<NotificationJob>().RunAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogError("In-process notification job failed: {Error}", PlanMi.Application.Common.SafeLog.Describe(ex)); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
