using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PlanMi.Api.Auth;
using PlanMi.Application.Consent;
using PlanMi.Domain.Enums;

namespace PlanMi.Api.Controllers;

/// <summary>KVKK metinleri. Tüm personel okur (hastayı bilgilendirmek için); yalnızca yönetici yeni sürüm yayınlar.</summary>
[ApiController]
[Route("api/v1/clinic/consent-texts")]
[Authorize(Policy = Policies.ClinicStaff)]
public sealed class ClinicConsentTextsController(ConsentTextService texts) : ControllerBase
{
    [HttpGet] public Task<ConsentTextsOverviewDto> Get(CancellationToken ct) => texts.GetOverviewAsync(ct);
    [HttpGet("{id:guid}")] public Task<ConsentTextDto> Version(Guid id, CancellationToken ct) => texts.GetVersionAsync(id, ct);
    [HttpGet("template/{kind}")] public Task<ConsentTemplateDto> Template(ConsentTextKind kind, CancellationToken ct) => texts.GetTemplateAsync(kind, ct);
    [HttpGet("upgrade-notice")]
    public async Task<ActionResult<ConsentTemplateUpgradeNoticeDto>> UpgradeNotice(CancellationToken ct) =>
        await texts.GetUpgradeNoticeAsync(ct) is { } n ? n : NoContent();
    [HttpPost("upgrade-notice/dismiss")]
    public async Task<IActionResult> DismissUpgradeNotice(CancellationToken ct) { await texts.DismissUpgradeNoticeAsync(ct); return NoContent(); }
    [HttpPost] public Task<ConsentTextDto> Publish(PublishConsentTextRequest r, CancellationToken ct) => texts.PublishAsync(r, ct);
}
