using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace PlanMi.Api.Infrastructure;

public static class RateLimitPolicies
{
    public const string Auth = "auth";
    public const string Public = "public";

    public static IServiceCollection AddPlanMiRateLimiting(this IServiceCollection services, IConfiguration config)
    {
        var authLimit = config.GetValue("RateLimits:AuthPerMinute", 10);
        var publicLimit = config.GetValue("RateLimits:PublicPerMinute", 60);
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = async (ctx, ct) =>
                await ctx.HttpContext.Response.WriteAsJsonAsync(new { status = 429, title = "common.tooManyRequests", errorCode = "common.tooManyRequests" }, ct);

            // Giriş/şifre sıfırlama: IP başına dakikada 10 istek (kaba kuvvete karşı; hesap kilidi ayrıca var).
            o.AddPolicy(Auth, ctx => RateLimitPartition.GetFixedWindowLimiter(Ip(ctx),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = authLimit, Window = TimeSpan.FromMinutes(1) }));

            // Herkese açık uçlar: IP başına dakikada 60 istek.
            o.AddPolicy(Public, ctx => RateLimitPartition.GetFixedWindowLimiter(Ip(ctx),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = publicLimit, Window = TimeSpan.FromMinutes(1) }));
        });
        return services;
    }

    private static string Ip(HttpContext ctx) => ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
