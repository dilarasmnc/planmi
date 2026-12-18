using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PlanMi.Api.Auth;
using PlanMi.Application.Clinics;
using PlanMi.Application.Common;

namespace PlanMi.Api.Controllers;

/// <summary>
/// Klinik kaynakları. Tüm personel okuyabilir; yazma kuralları servislerde (ClinicAccess):
/// yönetici her şeyi, hekim kendi müsaitliğini, sekreter acil blokları düzenler.
/// </summary>
[ApiController]
[Route("api/v1/clinic")]
[Authorize(Policy = Policies.ClinicStaff)]
public sealed class ClinicResourcesController(
    ClinicSettingsService settings, TreatmentTypeService treatments, UnitService units,
    DentistService dentists, AvailabilityBlocksService blocks) : ControllerBase
{
    // ---- Ayarlar ----
    [HttpGet("settings")] public Task<ClinicSettingsDto> GetSettings(CancellationToken ct) => settings.GetAsync(ct);
    [HttpPut("settings")] public Task<ClinicSettingsDto> PutSettings(UpdateClinicSettingsRequest r, CancellationToken ct) => settings.UpdateAsync(r, ct);
    [HttpGet("opening-hours")] public Task<IReadOnlyList<OpeningHourDto>> GetOpeningHours(CancellationToken ct) => settings.GetOpeningHoursAsync(ct);
    [HttpPut("opening-hours")] public Task<IReadOnlyList<OpeningHourDto>> PutOpeningHours(List<OpeningHourDto> r, CancellationToken ct) => settings.SetOpeningHoursAsync(r, ct);

    // ---- Tedavi türleri ----
    [HttpGet("treatment-types")]
    public Task<IReadOnlyList<TreatmentTypeDto>> ListTreatments([FromQuery] bool includeInactive = false, CancellationToken ct = default) => treatments.ListAsync(includeInactive, ct);
    [HttpPost("treatment-types")] public Task<TreatmentTypeDto> CreateTreatment(SaveTreatmentTypeRequest r, CancellationToken ct) => treatments.CreateAsync(r, ct);
    [HttpPut("treatment-types/{id:guid}")] public Task<TreatmentTypeDto> UpdateTreatment(Guid id, SaveTreatmentTypeRequest r, CancellationToken ct) => treatments.UpdateAsync(id, r, ct);
    [HttpPut("treatment-types/order")] public Task<IReadOnlyList<TreatmentTypeDto>> ReorderTreatments(ReorderRequest r, CancellationToken ct) => treatments.ReorderAsync(r, ct);
    [HttpDelete("treatment-types/{id:guid}")]
    public async Task<IActionResult> DeleteTreatment(Guid id, CancellationToken ct) { await treatments.DeactivateAsync(id, ct); return NoContent(); }

    // ---- Üniteler ----
    [HttpGet("units")]
    public Task<IReadOnlyList<UnitDto>> ListUnits([FromQuery] bool includeInactive = false, CancellationToken ct = default) => units.ListAsync(includeInactive, ct);
    [HttpPost("units")] public Task<UnitDto> CreateUnit(SaveUnitRequest r, CancellationToken ct) => units.CreateAsync(r, ct);
    [HttpPut("units/{id:guid}")] public Task<UnitDto> UpdateUnit(Guid id, SaveUnitRequest r, CancellationToken ct) => units.UpdateAsync(id, r, ct);
    [HttpPut("units/order")] public Task<IReadOnlyList<UnitDto>> ReorderUnits(ReorderRequest r, CancellationToken ct) => units.ReorderAsync(r, ct);
    [HttpDelete("units/{id:guid}")]
    public async Task<IActionResult> DeleteUnit(Guid id, CancellationToken ct) { await units.DeactivateAsync(id, ct); return NoContent(); }

    // ---- Hekimler ----
    [HttpGet("dentists")]
    public Task<IReadOnlyList<DentistDto>> ListDentists([FromQuery] bool includeInactive = false, CancellationToken ct = default) => dentists.ListAsync(includeInactive, ct);
    [HttpGet("dentists/{id:guid}")] public Task<DentistDto> GetDentist(Guid id, CancellationToken ct) => dentists.GetAsync(id, ct);
    [HttpPost("dentists")] public Task<DentistDto> CreateDentist(SaveDentistRequest r, CancellationToken ct) => dentists.CreateAsync(r, ct);
    [HttpPut("dentists/{id:guid}")] public Task<DentistDto> UpdateDentist(Guid id, SaveDentistRequest r, CancellationToken ct) => dentists.UpdateAsync(id, r, ct);
    [HttpPut("dentists/order")] public Task<IReadOnlyList<DentistDto>> ReorderDentists(ReorderRequest r, CancellationToken ct) => dentists.ReorderAsync(r, ct);
    [HttpDelete("dentists/{id:guid}")]
    public async Task<IActionResult> DeleteDentist(Guid id, CancellationToken ct) { await dentists.DeactivateAsync(id, ct); return NoContent(); }

    [HttpPost("dentists/{id:guid}/photo"), RequestSizeLimit(DentistService.MaxPhotoBytes + 64 * 1024)]
    public async Task<DentistDto> UploadPhoto(Guid id, IFormFile file, CancellationToken ct)
    {
        await using var s = file.OpenReadStream();
        return await dentists.SetPhotoAsync(id, s, file.ContentType, file.Length, ct);
    }

    [HttpGet("dentists/{id:guid}/schedule")] public Task<WeeklyScheduleDto> GetSchedule(Guid id, CancellationToken ct) => dentists.GetScheduleAsync(id, ct);
    [HttpPut("dentists/{id:guid}/schedule")]
    public Task<WeeklyScheduleDto> PutSchedule(Guid id, List<DayScheduleDto> days, CancellationToken ct) => dentists.SetScheduleAsync(id, days, ct);

    // ---- İzin / tatil ----
    [HttpGet("time-offs")]
    public Task<IReadOnlyList<TimeOffDto>> ListTimeOffs([FromQuery] DateTimeOffset from, [FromQuery] DateTimeOffset to, [FromQuery] Guid? dentistId, CancellationToken ct)
        => blocks.ListTimeOffsAsync(from.UtcDateTime, to.UtcDateTime, dentistId, ct);
    [HttpPost("time-offs")] public Task<TimeOffDto> CreateTimeOff(SaveTimeOffRequest r, CancellationToken ct) => blocks.CreateTimeOffAsync(r, ct);
    [HttpDelete("time-offs/{id:guid}")]
    public async Task<IActionResult> DeleteTimeOff(Guid id, CancellationToken ct) { await blocks.DeleteTimeOffAsync(id, ct); return NoContent(); }

    // ---- Acil blokları ----
    [HttpGet("reserved-blocks")]
    public Task<IReadOnlyList<ReservedBlockDto>> ListBlocks([FromQuery] DateTimeOffset from, [FromQuery] DateTimeOffset to, [FromQuery] Guid? dentistId, CancellationToken ct)
        => blocks.ListReservedBlocksAsync(from.UtcDateTime, to.UtcDateTime, dentistId, ct);
    [HttpPost("reserved-blocks")] public Task<ReservedBlockDto> CreateBlock(SaveReservedBlockRequest r, CancellationToken ct) => blocks.CreateReservedBlockAsync(r, ct);
    [HttpDelete("reserved-blocks/{id:guid}")]
    public async Task<IActionResult> DeleteBlock(Guid id, CancellationToken ct) { await blocks.DeleteReservedBlockAsync(id, ct); return NoContent(); }
}
