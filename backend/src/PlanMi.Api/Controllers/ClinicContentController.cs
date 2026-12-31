using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PlanMi.Api.Auth;
using PlanMi.Application.Pages;

namespace PlanMi.Api.Controllers;

/// <summary>
/// AI içerik asistanı ve yasak ifade denetimi (3.7). Taslak üretme/uygulama/vazgeçme yalnızca yönetici (servis denetler);
/// denetim (yalnızca okur) tüm personele açık. Taslaklar hiçbir sayfa alanına yazılmaz.
/// </summary>
[ApiController]
[Route("api/v1/clinic/content")]
[Authorize(Policy = Policies.ClinicStaff)]
public sealed class ClinicContentController(ContentDraftService drafts) : ControllerBase
{
    [HttpGet("assistant")] public ContentAssistantInfo Info() => drafts.Info();
    [HttpPost("check")] public Task<ContentCheckResponse> Check(ContentCheckRequest r, CancellationToken ct) => drafts.CheckAsync(r, ct);
    [HttpPost("drafts")] public Task<ContentDraftDto> Create(CreateContentDraftRequest r, CancellationToken ct) => drafts.CreateAsync(r, ct);
    [HttpPost("drafts/{id:guid}/apply")]
    public Task<ApplyContentDraftResult> Apply(Guid id, ApplyContentDraftRequest r, CancellationToken ct) => drafts.ApplyAsync(id, r, ct);
    [HttpPost("drafts/{id:guid}/discard")]
    public async Task<IActionResult> Discard(Guid id, CancellationToken ct) { await drafts.DiscardAsync(id, ct); return NoContent(); }
}
