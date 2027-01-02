using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PlanMi.Api.Auth;
using PlanMi.Application.Appointments;
using PlanMi.Application.Scheduling;

namespace PlanMi.Api.Controllers;

/// <summary>
/// Klinik paneli randevuları. Yetki kuralları serviste: yönetici/sekreter tüm hekimler, hekim yalnızca kendisi.
/// Çakışma hataları 409 + errorCode döner; <c>appointment.outsideWorkingHours</c> alınırsa arayüz
/// "mesai dışı, yine de kaydet" onayı sorar ve isteği <c>allowOutsideWorkingHours=true</c> ile tekrarlar.
/// </summary>
[ApiController]
[Route("api/v1/clinic")]
[Authorize(Policy = Policies.ClinicStaff)]
public sealed class AppointmentsController(AppointmentService appointments, AvailabilityService availability,
    TreatmentSeriesService series) : ControllerBase
{
    /// <summary>Müsait slotlar. <c>from</c> klinik saat dilimindeki gün (yyyy-MM-dd), <c>days</c> 1–14.</summary>
    [HttpGet("availability")]
    public Task<IReadOnlyList<SlotDto>> Availability([FromQuery] Guid treatmentTypeId, [FromQuery] DateOnly from,
        [FromQuery] int days = 1, [FromQuery] Guid? dentistId = null, [FromQuery] bool emergency = false, CancellationToken ct = default) =>
        availability.GetSlotsAsync(new AvailabilityRequest(treatmentTypeId, from, days, dentistId, emergency), ct);

    [HttpGet("appointments")]
    public Task<IReadOnlyList<AppointmentListItem>> List([FromQuery] DateTimeOffset from, [FromQuery] DateTimeOffset to,
        [FromQuery] Guid? dentistId = null, [FromQuery] Guid? unitId = null, [FromQuery] bool includeCancelled = false, CancellationToken ct = default) =>
        appointments.ListAsync(from.UtcDateTime, to.UtcDateTime, dentistId, unitId, includeCancelled, ct);

    [HttpGet("appointments/pending")] public Task<PendingAppointmentsDto> Pending(CancellationToken ct) => appointments.PendingAsync(ct);

    [HttpGet("dashboard")] public Task<DashboardDto> Dashboard(CancellationToken ct) => appointments.DashboardAsync(ct);

    [HttpGet("appointments/{id:guid}")]
    public Task<AppointmentDetail> Get(Guid id, CancellationToken ct) => appointments.GetAsync(id, ct);

    [HttpPost("appointments")]
    public async Task<ActionResult<AppointmentDetail>> Create(CreateAppointmentRequest r, CancellationToken ct)
    {
        var a = await appointments.CreateAsync(r, ct);
        return CreatedAtAction(nameof(Get), new { id = a.Appointment.Id }, a);
    }

    [HttpPut("appointments/{id:guid}")]
    public Task<AppointmentDetail> Update(Guid id, UpdateAppointmentRequest r, CancellationToken ct) => appointments.UpdateAsync(id, r, ct);

    /// <summary>Takvimde sürükle-bırak.</summary>
    [HttpPost("appointments/{id:guid}/move")]
    public Task<AppointmentDetail> Move(Guid id, MoveAppointmentRequest r, CancellationToken ct) => appointments.MoveAsync(id, r, ct);

    [HttpPost("appointments/{id:guid}/status")]
    public Task<AppointmentDetail> Status(Guid id, ChangeStatusRequest r, CancellationToken ct) => appointments.ChangeStatusAsync(id, r, ct);

    [HttpPost("appointments/{id:guid}/notes")]
    public Task<AppointmentNoteDto> AddNote(Guid id, AddNoteRequest r, CancellationToken ct) => appointments.AddNoteAsync(id, r, ct);

    // ---- Çok seanslı tedavi serileri ----
    [HttpGet("series")]
    public Task<IReadOnlyList<SeriesDto>> ListSeries([FromQuery] Guid? patientId = null, [FromQuery] bool includeCancelled = false,
        CancellationToken ct = default) => series.ListAsync(patientId, includeCancelled, ct);

    [HttpGet("series/{id:guid}")] public Task<SeriesDto> GetSeries(Guid id, CancellationToken ct) => series.GetAsync(id, ct);

    [HttpPost("series")]
    public async Task<ActionResult<SeriesDto>> CreateSeries(CreateSeriesRequest r, CancellationToken ct)
    {
        var s = await series.CreateAsync(r, ct);
        return CreatedAtAction(nameof(GetSeries), new { id = s.Id }, s);
    }

    [HttpPut("series/{id:guid}/sessions/{sessionNo:int}")]
    public Task<SeriesDto> ReplanSession(Guid id, int sessionNo, ReplanSessionRequest r, CancellationToken ct) =>
        series.ReplanSessionAsync(id, sessionNo, r, ct);

    [HttpPost("series/{id:guid}/cancel")]
    public Task<SeriesDto> CancelSeries(Guid id, CancelSeriesRequest r, CancellationToken ct) => series.CancelAsync(id, r, ct);

    [HttpGet("patients")]
    public Task<IReadOnlyList<PatientDto>> SearchPatients([FromQuery] string? q, CancellationToken ct) => appointments.SearchPatientsAsync(q, ct);
}
