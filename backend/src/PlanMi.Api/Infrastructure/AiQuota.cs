using System.Threading.RateLimiting;
using PlanMi.Application.Ai;

namespace PlanMi.Api.Infrastructure;

/// <summary>IP başına saatte `RateLimits__AiPerHour` (varsayılan 20) dış AI çağrısı.</summary>
public sealed class AiQuota(IConfiguration config) : IAiQuota, IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(key =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = config.GetValue("RateLimits:AiPerHour", 20),
            Window = TimeSpan.FromHours(1),
        }));

    public bool TryAcquire(string? partitionKey)
    {
        using var lease = _limiter.AttemptAcquire(partitionKey ?? "unknown");
        return lease.IsAcquired;
    }

    public void Dispose() => _limiter.Dispose();
}
