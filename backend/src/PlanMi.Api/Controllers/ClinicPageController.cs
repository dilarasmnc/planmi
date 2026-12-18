using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PlanMi.Api.Auth;
using PlanMi.Application.Common;
using PlanMi.Application.Pages;
using PlanMi.Domain.Common;

namespace PlanMi.Api.Controllers;

/// <summary>Tanıtım sayfası düzenleyicisi. Personel okur, yalnızca yönetici yazar (PageService).</summary>
[ApiController]
[Route("api/v1/clinic/page")]
[Authorize(Policy = Policies.ClinicStaff)]
public sealed class ClinicPageController(PageService pages, PublicPageService publicPages) : ControllerBase
{
    private const long UploadLimit = ImageUpload.MaxBytes + 64 * 1024;

    [HttpGet] public Task<PageDto> Get(CancellationToken ct) => pages.GetAsync(ct);
    /// <summary>Herkese açık sayfanın taslak dahil önizlemesi (yalnızca yönetici).</summary>
    [HttpGet("preview")] public Task<PublicClinicPageDto> Preview(CancellationToken ct) => publicPages.GetPreviewAsync(ct);
    [HttpPut] public Task<PageDto> Update(SavePageRequest r, CancellationToken ct) => pages.UpdateAsync(r, ct);
    [HttpPut("sections")] public Task<PageDto> Sections(SaveSectionsRequest r, CancellationToken ct) => pages.SetSectionsAsync(r, ct);
    [HttpPut("social-links")] public Task<PageDto> Social(SaveSocialLinksRequest r, CancellationToken ct) => pages.SetSocialLinksAsync(r, ct);
    [HttpPost("publish")] public Task<PageDto> Publish(PublishRequest r, CancellationToken ct) => pages.PublishAsync(r, ct);

    [HttpPost("logo"), RequestSizeLimit(UploadLimit)]
    public Task<PageDto> Logo(IFormFile file, CancellationToken ct) => Image(PageImageKind.Logo, file, ct);
    [HttpPost("cover"), RequestSizeLimit(UploadLimit)]
    public Task<PageDto> Cover(IFormFile file, CancellationToken ct) => Image(PageImageKind.Cover, file, ct);
    [HttpDelete("logo")] public Task<PageDto> RemoveLogo(CancellationToken ct) => pages.RemoveImageAsync(PageImageKind.Logo, ct);
    [HttpDelete("cover")] public Task<PageDto> RemoveCover(CancellationToken ct) => pages.RemoveImageAsync(PageImageKind.Cover, ct);

    private async Task<PageDto> Image(PageImageKind kind, IFormFile file, CancellationToken ct)
    {
        await using var s = file.OpenReadStream();
        return await pages.SetImageAsync(kind, s, file.Length, ct);
    }

    [HttpPost("gallery"), RequestSizeLimit(UploadLimit)]
    public async Task<PageDto> AddGallery(IFormFile file, [FromForm] string? captionTr, [FromForm] string? captionEn, CancellationToken ct)
    {
        await using var s = file.OpenReadStream();
        return await pages.AddGalleryImageAsync(s, file.Length, new LocalizedText { Tr = captionTr, En = captionEn }, ct);
    }
    [HttpPut("gallery/order")] public Task<PageDto> ReorderGallery(ReorderRequest r, CancellationToken ct) => pages.ReorderGalleryAsync(r, ct);
    [HttpPut("gallery/{id:guid}")] public Task<PageDto> UpdateGallery(Guid id, SaveCaptionRequest r, CancellationToken ct) => pages.UpdateGalleryImageAsync(id, r, ct);
    [HttpDelete("gallery/{id:guid}")] public Task<PageDto> DeleteGallery(Guid id, CancellationToken ct) => pages.DeleteGalleryImageAsync(id, ct);

    [HttpPost("faqs")] public Task<PageDto> AddFaq(SaveFaqRequest r, CancellationToken ct) => pages.AddFaqAsync(r, ct);
    [HttpPut("faqs/order")] public Task<PageDto> ReorderFaqs(ReorderRequest r, CancellationToken ct) => pages.ReorderFaqsAsync(r, ct);
    [HttpPut("faqs/{id:guid}")] public Task<PageDto> UpdateFaq(Guid id, SaveFaqRequest r, CancellationToken ct) => pages.UpdateFaqAsync(id, r, ct);
    [HttpDelete("faqs/{id:guid}")] public Task<PageDto> DeleteFaq(Guid id, CancellationToken ct) => pages.DeleteFaqAsync(id, ct);
}
