namespace PlanMi.Api.Infrastructure;

/// <summary>
/// API yanıtlarının güvenlik başlıkları. API yalnızca JSON ve yüklenmiş görseller (/files) sunar; hiçbir yanıt bir sayfada
/// çerçeve içinde açılmamalı veya betik çalıştırmamalı. Web arayüzünün başlıkları ayrıdır (frontend/security-headers.ts).
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext ctx)
    {
        ctx.Response.OnStarting(() =>
        {
            var h = ctx.Response.Headers;
            h.XContentTypeOptions = "nosniff";
            h.XFrameOptions = "DENY";
            h["Referrer-Policy"] = "no-referrer";
            h.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
            h["Cross-Origin-Resource-Policy"] = ctx.Request.Path.StartsWithSegments("/files") ? "cross-origin" : "same-site";
            // Klinik/hasta verisi içeren yanıtlar tarayıcı veya ara sunucu önbelleğine yazılmaz (kendi Cache-Control'ünü
            // belirleyen uçlar — herkese açık sayfa, site haritası, görseller — buna dahil değil).
            if (ctx.Request.Path.StartsWithSegments("/api") && !h.ContainsKey("Cache-Control")) h.CacheControl = "no-store";
            return Task.CompletedTask;
        });
        return next(ctx);
    }
}
