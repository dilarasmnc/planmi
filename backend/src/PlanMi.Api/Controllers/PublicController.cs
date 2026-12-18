using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PlanMi.Api.Infrastructure;
using PlanMi.Application.Pages;

namespace PlanMi.Api.Controllers;

/// <summary>Herkese açık uçlar (giriş gerekmez). IP başına rate limit; yanıtlar kısa süre önbelleğe alınabilir.</summary>
[ApiController]
[Route("api/v1/public")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.Public)]
public sealed class PublicController(PublicPageService pages) : ControllerBase
{
    [HttpGet("clinics/{slug}")]
    public async Task<PublicClinicPageDto> Clinic(string slug, CancellationToken ct)
    {
        var dto = await pages.GetPublishedAsync(slug, ct);
        // Yayındaki sayfada kaydedilen değişiklik hemen görünmeli (onaylı karar): tarayıcı/CDN her seferinde yeniden sorar.
        Response.Headers.CacheControl = "no-cache";
        return dto;
    }

    [HttpGet("sitemap.xml")]
    public async Task<ContentResult> Sitemap(CancellationToken ct)
    {
        Response.Headers.CacheControl = "public, max-age=3600";
        return Content(await pages.SitemapAsync(ct), "application/xml; charset=utf-8");
    }
}
