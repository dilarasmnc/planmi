using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PlanMi.Api.Auth;
using PlanMi.Application.Reports;

namespace PlanMi.Api.Controllers;

/// <summary>Klinik raporları. Yetki servis içinde: yönetici tümü, hekim yalnızca kendisi, sekreter yok.</summary>
[ApiController]
[Route("api/v1/clinic/reports")]
[Authorize(Policy = Policies.ClinicStaff)]
public sealed class ReportsController(ReportService reports) : ControllerBase
{
    /// <summary><c>from</c>/<c>to</c>: klinik yerel günleri (dahil), en fazla 366 gün.</summary>
    [HttpGet]
    public Task<ReportDto> Get([FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] Guid? dentistId, CancellationToken ct) =>
        reports.GetAsync(from, to, dentistId, ct);
}
