using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace PlanMi.Api.Infrastructure;

public static class RateLimitPolicies
{
    public const string Auth = "auth";
    public const string Refresh = "refresh";
    public const string Public = "public";
    public const string Otp = "otp";
    public const string Booking = "booking";

    public static IServiceCollection AddPlanMiRateLimiting(this IServiceCollection services, IConfiguration config)
    {
        var authLimit = config.GetValue("RateLimits:AuthPerMinute", 10);
        var publicLimit = config.GetValue("RateLimits:PublicPerMinute", 60);
        var refreshLimit = config.GetValue("RateLimits:RefreshPerMinute", 120);
        var otpLimit = config.GetValue("RateLimits:OtpPerHour", 10);
        var bookingLimit = config.GetValue("RateLimits:BookingPerHour", 20);
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = async (ctx, ct) =>
                await ctx.HttpContext.Response.WriteAsJsonAsync(new { status = 429, title = "common.tooManyRequests", errorCode = "common.tooManyRequests" }, ct);

            // Giriş/şifre sıfırlama: IP başına dakikada 10 istek (kaba kuvvete karşı; hesap kilidi ayrıca var).
            o.AddPolicy(Auth, ctx => RateLimitPartition.GetFixedWindowLimiter(Ip(ctx),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = authLimit, Window = TimeSpan.FromMinutes(1) }));

            // Oturum yenileme: refresh token 256 bit rastgele olduğu için kaba kuvvet riski yok; giriş sınırına bağlanırsa
            // aynı IP'yi paylaşan klinik ekibi sayfa yeniledikçe oturumdan düşer. Ayrı ve geniş sınır (IP başına dakikada 120).
            o.AddPolicy(Refresh, ctx => RateLimitPartition.GetFixedWindowLimiter(Ip(ctx),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = refreshLimit, Window = TimeSpan.FromMinutes(1) }));

            // Herkese açık uçlar: IP başına dakikada 60 istek.
            o.AddPolicy(Public, ctx => RateLimitPartition.GetFixedWindowLimiter(Ip(ctx),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = publicLimit, Window = TimeSpan.FromMinutes(1) }));

            // E-posta kodu gönderme: IP başına saatte 10 (formla rastgele adreslere e-posta gönderip kotayı tüketmeye karşı;
            // e-posta başına saatte 5 kod ve 60 sn yeniden gönderim sınırı ayrıca serviste).
            o.AddPolicy(Otp, ctx => RateLimitPartition.GetFixedWindowLimiter(Ip(ctx),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = otpLimit, Window = TimeSpan.FromHours(1) }));

            // Online randevu yazma işlemleri (oluşturma, hasta iptal/taşıma): IP başına saatte 20.
            o.AddPolicy(Booking, ctx => RateLimitPartition.GetFixedWindowLimiter(Ip(ctx),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = bookingLimit, Window = TimeSpan.FromHours(1) }));
        });
        return services;
    }

    private static string Ip(HttpContext ctx) => ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
