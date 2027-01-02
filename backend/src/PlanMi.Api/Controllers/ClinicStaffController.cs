using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PlanMi.Api.Auth;
using PlanMi.Application.Admin;
using PlanMi.Application.Staff;

namespace PlanMi.Api.Controllers;

/// <summary>Klinik personeli yönetimi. Klinik token'dan gelir; URL'de klinik Id'si yoktur.</summary>
[ApiController]
[Route("api/v1/clinic/staff")]
[Authorize(Policy = Policies.ClinicAdmin)]
public sealed class ClinicStaffController(StaffService svc) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<StaffItem>> List(CancellationToken ct) => svc.ListAsync(ct);

    [HttpPost]
    public Task<CreateUserResult> Create(CreateStaffRequest req, CancellationToken ct) => svc.CreateAsync(req, ct);

    [HttpPut("{id:guid}")]
    public Task<StaffItem> Update(Guid id, UpdateStaffRequest req, CancellationToken ct) => svc.UpdateAsync(id, req, ct);

    /// <summary>Personelin tüm cihazlardaki oturumlarını kapatır (ör. kaybolan telefon).</summary>
    [HttpPost("{id:guid}/revoke-sessions")]
    public async Task<object> RevokeSessions(Guid id, CancellationToken ct) => new { closedSessions = await svc.RevokeSessionsAsync(id, ct) };

    [HttpPost("{id:guid}/password-reset")]
    public async Task<object> PasswordReset(Guid id, CancellationToken ct) => new { emailSent = await svc.ResendInvitationAsync(id, ct) };
}
