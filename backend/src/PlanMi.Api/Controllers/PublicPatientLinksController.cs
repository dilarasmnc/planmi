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
public sealed class PublicPatientLinksController(PatientLinkService links, PlanMi.Application.Privacy.DataRequestService dataRequests)
    : ControllerBase
{
    /// <summary>Silme talebi sayfası (e-postadaki /veri-silme#t=…): klinik adı ve açık talebin durumu.</summary>
    [HttpGet("data-requests")]
    [EnableRateLimiting(RateLimitPolicies.Public)]
    public async Task<PlanMi.Application.Privacy.PatientDataRequestDto> DataRequest(
        [FromHeader(Name = PublicBookingController.TokenHeader)] string? token, CancellationToken ct)
    {
        var result = await dataRequests.GetForPatientAsync(token ?? "", ct);
        Response.Headers.CacheControl = "no-store";
        return result;
    }

    /// <summary>Silme talebi oluştur (açık talep varsa aynısı döner).</summary>
    [HttpPost("data-requests")]
    public async Task<PlanMi.Application.Privacy.PatientDataRequestDto> CreateDataRequest(
        [FromHeader(Name = PublicBookingController.TokenHeader)] string? token, CancellationToken ct)
    {
        var result = await dataRequests.CreateForPatientAsync(token ?? "", ct);
        Response.Headers.CacheControl = "no-store";
        return result;
    }

    /// <summary>Kontrol hatırlatmalarını durdur (e-postadaki "bu hatırlatmaları almak istemiyorum").</summary>
    [HttpPost("reminders/unsubscribe")]
    public async Task<UnsubscribeResult> Unsubscribe([FromHeader(Name = PublicBookingController.TokenHeader)] string? token, CancellationToken ct)
    {
        var result = await links.UnsubscribeCheckupAsync(token ?? "", ct);
        Response.Headers.CacheControl = "no-store";
        return result;
    }

    /// <summary>Memnuniyet anketi başlığı (e-postadaki /anket#t=…). Okuma genel herkese açık limitte.</summary>
    [HttpGet("surveys")]
    [EnableRateLimiting(RateLimitPolicies.Public)]
    public async Task<PatientSurveyDto> Survey([FromHeader(Name = PublicBookingController.TokenHeader)] string? token, CancellationToken ct)
    {
        var result = await links.GetSurveyAsync(token ?? "", ct);
        Response.Headers.CacheControl = "no-store";
        return result;
    }

    /// <summary>Anket yanıtı (tek kullanımlık).</summary>
    [HttpPost("surveys")]
    public async Task<SurveyThanksDto> SubmitSurvey([FromHeader(Name = PublicBookingController.TokenHeader)] string? token,
        SubmitSurveyRequest request, CancellationToken ct)
    {
        var result = await links.SubmitSurveyAsync(token ?? "", request, ct);
        Response.Headers.CacheControl = "no-store";
        return result;
    }
}
