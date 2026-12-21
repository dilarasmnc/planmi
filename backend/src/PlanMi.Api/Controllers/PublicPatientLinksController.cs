using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PlanMi.Api.Infrastructure;
using PlanMi.Application.Booking;

namespace PlanMi.Api.Controllers;

/// <summary>E-postadaki tek amaçlı hasta bağlantıları (giriş yok, belirteç başlıkta). Yazma işlemleri saatlik randevu limitinde.</summary>
[ApiController]
[Route("api/v1/public")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.Booking)]
public sealed class PublicPatientLinksController(PatientLinkService links) : ControllerBase
{
    /// <summary>Kontrol hatırlatmalarını durdur (e-postadaki "bu hatırlatmaları almak istemiyorum").</summary>
    [HttpPost("reminders/unsubscribe")]
    public async Task<UnsubscribeResult> Unsubscribe([FromHeader(Name = PublicBookingController.TokenHeader)] string? token, CancellationToken ct)
    {
        var result = await links.UnsubscribeCheckupAsync(token ?? "", ct);
        Response.Headers.CacheControl = "no-store";
        return result;
    }
}
