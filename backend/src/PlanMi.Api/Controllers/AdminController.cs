using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PlanMi.Api.Auth;
using PlanMi.Application.Admin;
using PlanMi.Application.Common;
using PlanMi.Domain.Enums;
using PlanMi.Jobs.Privacy;

namespace PlanMi.Api.Controllers;

/// <summary>Platform yönetimi — yalnızca süper admin (platform token'ı).</summary>
[ApiController]
[Route("api/v1/admin")]
[Authorize(Policy = Policies.SuperAdmin)]
public sealed class AdminController(SuperAdminService svc) : ControllerBase
{
    /// <summary>Süper adminin özet sayfası: platform sayıları ve son KVKK gece işi.</summary>
    [HttpGet("summary")]
    public Task<PlatformSummary> Summary(CancellationToken ct) => svc.SummaryAsync(KvkkJob.JobName, ct);

    // ---- Klinikler ----
    [HttpGet("clinics")]
    public Task<PagedResult<ClinicListItem>> ListClinics([FromQuery] string? search, [FromQuery] ClinicStatus? status,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
        => svc.ListClinicsAsync(search, status, page, pageSize, ct);

    [HttpGet("clinics/{id:guid}")]
    public Task<ClinicDetail> GetClinic(Guid id, CancellationToken ct) => svc.GetClinicAsync(id, ct);

    [HttpPost("clinics")]
    public async Task<ActionResult<CreateClinicResult>> CreateClinic(CreateClinicRequest req, CancellationToken ct)
    {
        var res = await svc.CreateClinicAsync(req, ct);
        return CreatedAtAction(nameof(GetClinic), new { id = res.ClinicId }, res);
    }

    [HttpPut("clinics/{id:guid}")]
    public Task<ClinicDetail> UpdateClinic(Guid id, UpdateClinicRequest req, CancellationToken ct) => svc.UpdateClinicAsync(id, req, ct);

    [HttpPost("clinics/{id:guid}/suspend")]
    public async Task<IActionResult> Suspend(Guid id, SuspendClinicRequest req, CancellationToken ct)
    {
        await svc.SuspendClinicAsync(id, req, ct);
        return NoContent();
    }

    [HttpPost("clinics/{id:guid}/activate")]
    public async Task<IActionResult> Activate(Guid id, CancellationToken ct)
    {
        await svc.ActivateClinicAsync(id, ct);
        return NoContent();
    }

    /// <summary>Kliniğin panelini görüntülemek için kısa süreli token. Varsayılan salt okunur.</summary>
    [HttpPost("clinics/{id:guid}/view-session")]
    public Task<ViewSessionResult> ViewSession(Guid id, ViewSessionRequest req, CancellationToken ct) => svc.StartViewSessionAsync(id, req, ct);

    // ---- Kullanıcılar ----
    [HttpGet("users")]
    public Task<PagedResult<UserListItem>> ListUsers([FromQuery] Guid? clinicId, [FromQuery] UserRole? role, [FromQuery] string? search,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
        => svc.ListUsersAsync(clinicId, role, search, page, pageSize, ct);

    [HttpPost("users")]
    public Task<CreateUserResult> CreateUser(CreateUserRequest req, CancellationToken ct) => svc.CreateUserAsync(req, ct);

    [HttpPut("users/{id:guid}/role")]
    public async Task<IActionResult> ChangeRole(Guid id, ChangeRoleRequest req, CancellationToken ct)
    {
        await svc.ChangeRoleAsync(id, req, ct);
        return NoContent();
    }

    [HttpPost("users/{id:guid}/deactivate")]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken ct)
    {
        await svc.SetUserActiveAsync(id, false, ct);
        return NoContent();
    }

    [HttpPost("users/{id:guid}/activate")]
    public async Task<IActionResult> ActivateUser(Guid id, CancellationToken ct)
    {
        await svc.SetUserActiveAsync(id, true, ct);
        return NoContent();
    }

    [HttpPost("users/{id:guid}/password-reset")]
    public async Task<object> PasswordReset(Guid id, CancellationToken ct) => new { emailSent = await svc.InitiatePasswordResetAsync(id, ct) };

    // ---- Audit log ----
    [HttpGet("audit-logs")]
    public Task<PagedResult<AuditLogItem>> AuditLogs([FromQuery] Guid? clinicId, [FromQuery] Guid? actorUserId, [FromQuery] string? action,
        [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
        => svc.ListAuditLogsAsync(clinicId, actorUserId, action, from?.ToUniversalTime(), to?.ToUniversalTime(), page, pageSize, ct);
}
