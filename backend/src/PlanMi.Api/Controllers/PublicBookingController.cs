using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PlanMi.Api.Infrastructure;
using PlanMi.Application.Booking;

namespace PlanMi.Api.Controllers;

/// <summary>
/// Hasta online randevu akışı (giriş yok). Okuma uçları genel herkese açık limitte; e-posta kodu ve randevu yazma
/// işlemleri ayrı, saatlik IP limitlerinde. Yanıtlar önbelleğe alınmaz (slotlar ve belirteçler kişiye/ana özgüdür).
/// </summary>
[ApiController]
[Route("api/v1/public")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.Public)]
public sealed class PublicBookingController(OnlineBookingService booking) : ControllerBase
{
    [HttpGet("clinics/{slug}/booking/options")]
    public Task<BookingOptionsDto> Options(string slug, CancellationToken ct) => NoStore(booking.GetOptionsAsync(slug, ct));

    [HttpGet("clinics/{slug}/booking/slots")]
    public Task<IReadOnlyList<BookingSlotDto>> Slots(string slug, [FromQuery] Guid treatmentTypeId, [FromQuery] Guid? dentistId,
        [FromQuery] DateOnly from, [FromQuery] int days = 7, CancellationToken ct = default) =>
        NoStore(booking.GetSlotsAsync(slug, treatmentTypeId, dentistId, from, days, ct));

    /// <summary>Adım 1: şikâyette acil belirti (her zaman, yerel) + isteğe bağlı AI tedavi önerisi (yalnızca AI aktarım onayıyla).</summary>
    [HttpPost("clinics/{slug}/booking/complaint-check")]
    public async Task<ActionResult<ComplaintCheckResult>> CheckComplaint(string slug, ComplaintCheckRequest request, CancellationToken ct) =>
        Ok(await booking.CheckComplaintAsync(slug, request, ct));

    [HttpPost("clinics/{slug}/booking/verification-codes")]
    [EnableRateLimiting(RateLimitPolicies.Otp)]
    public async Task<ActionResult<SendCodeResult>> SendCode(string slug, SendCodeRequest request, CancellationToken ct) =>
        Accepted(await NoStore(booking.SendCodeAsync(slug, request, ct)));

    [HttpPost("clinics/{slug}/booking/appointments")]
    [EnableRateLimiting(RateLimitPolicies.Booking)]
    public async Task<ActionResult<OnlineAppointmentResult>> Create(string slug, CreateOnlineAppointmentRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await NoStore(booking.CreateAsync(slug, request, ct)));

    // --- e-postadaki yönetim bağlantısı (/randevu#t={token}; parça sunucuya gitmez). Belirteç adreste değil başlıkta gelir: API istek
    // loglarına ve ara katman kayıtlarına yazılmaz.

    public const string TokenHeader = "X-Appointment-Token";

    [HttpGet("appointments/manage")]
    public Task<PatientAppointmentDto> Managed([FromHeader(Name = TokenHeader)] string? token, CancellationToken ct) =>
        NoStore(booking.GetManagedAsync(token ?? "", ct));

    [HttpGet("appointments/manage/slots")]
    public Task<IReadOnlyList<BookingSlotDto>> ManagedSlots([FromHeader(Name = TokenHeader)] string? token, [FromQuery] Guid? dentistId,
        [FromQuery] DateOnly from, [FromQuery] int days = 7, CancellationToken ct = default) =>
        NoStore(booking.GetManagedSlotsAsync(token ?? "", dentistId, from, days, ct));

    [HttpPost("appointments/manage/cancel")]
    [EnableRateLimiting(RateLimitPolicies.Booking)]
    public Task<PatientAppointmentDto> Cancel([FromHeader(Name = TokenHeader)] string? token, PatientCancelRequest request, CancellationToken ct) =>
        NoStore(booking.CancelManagedAsync(token ?? "", request, ct));

    [HttpPost("appointments/manage/reschedule")]
    [EnableRateLimiting(RateLimitPolicies.Booking)]
    public Task<PatientAppointmentDto> Reschedule([FromHeader(Name = TokenHeader)] string? token, PatientRescheduleRequest request, CancellationToken ct) =>
        NoStore(booking.RescheduleManagedAsync(token ?? "", request, ct));

    private async Task<T> NoStore<T>(Task<T> task)
    {
        var result = await task;
        Response.Headers.CacheControl = "no-store";
        return result;
    }
}
