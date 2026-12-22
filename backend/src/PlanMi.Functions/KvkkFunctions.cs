using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using PlanMi.Domain.Enums;
using PlanMi.Jobs.Privacy;

namespace PlanMi.Functions;

/// <summary>
/// KVKK gece işi (4.3): her gece 03:00 Europe/Istanbul. Türkiye 2016'dan beri yaz saati uygulamıyor (sabit UTC+3), bu yüzden zamanlama
/// UTC 00:00 olarak yazılır (Linux tüketim planında WEBSITE_TIME_ZONE desteklenmez). Saat dilimi kuralı değişirse burası güncellenir.
/// </summary>
public sealed class KvkkFunctions(KvkkJob job, ILogger<KvkkFunctions> log)
{
    [Function("KvkkNightly")]
    public async Task Run([TimerTrigger("0 0 0 * * *")] TimerInfo timer, CancellationToken ct)
    {
        if (timer.IsPastDue) log.LogWarning("KVKK timer is running late.");
        var run = await job.RunAsync(JobTrigger.Schedule, dryRun: false, null, ct);
        if (run.ErrorCount > 0) log.LogError("KVKK job finished with {Count} error(s).", run.ErrorCount);
    }
}
