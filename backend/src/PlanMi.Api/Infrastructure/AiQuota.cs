using System.Threading.RateLimiting;
using PlanMi.Application.Ai;

namespace PlanMi.Api.Infrastructure;

/// <summary>
/// Dış AI çağrısı kotası (saatlik sabit pencere): tedavi önerisi IP başına `RateLimits__AiPerHour` (varsayılan 20);
/// içerik asistanı (`content:{klinik}` anahtarı) klinik başına `RateLimits__AiContentPerHour` (varsayılan 30).
/// </summary>
public sealed class AiQuota(IConfiguration config) : IAiQuota, IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(key =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = key.StartsWith("content:", StringComparison.Ordinal)
                ? config.GetValue("RateLimits:AiContentPerHour", 30)
                : config.GetValue("RateLimits:AiPerHour", 20),
            Window = TimeSpan.FromHours(1),
        }));

    public bool TryAcquire(string? partitionKey)
    {
        using var lease = _limiter.AttemptAcquire(partitionKey ?? "unknown");
        return lease.IsAcquired;
    }

    public void Dispose() => _limiter.Dispose();
}
