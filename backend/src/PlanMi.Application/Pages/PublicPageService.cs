using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Clinics;
using PlanMi.Application.Common;
using PlanMi.Domain.Common;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Pages;

// Herkese açık sözleşme: yalnızca tanıtım için gereken alanlar. Fiyat, not, hasta, kullanıcı/hesap bilgisi,
// iç kimlikler (UserId), anket sonuçları ASLA burada yer almaz (yönetmelik + KVKK). Testler bunu denetler.
public sealed record PublicDentistDto(Guid Id, string FullName, string? Title, LocalizedText Specialty, LocalizedText Education,
    LocalizedText Bio, int? ExperienceYears, string? PhotoUrl);
/// <summary><c>CanBookOnline</c> false ise (acil tür veya online kapalı) sayfa randevu bağlantısı yerine klinik telefonunu gösterir.</summary>
public sealed record PublicTreatmentDto(Guid Id, LocalizedText Name, LocalizedText Description, int DurationMinutes, bool IsMultiSession, bool CanBookOnline);
public sealed record PublicOpeningHourDto(DayOfWeek DayOfWeek, TimeOnly? Open, TimeOnly? Close, bool IsClosed);
public sealed record PublicFaqDto(LocalizedText Question, LocalizedText Answer);
public sealed record PublicGalleryImageDto(string Url, LocalizedText Caption);

public sealed record PublicClinicPageDto(
    string Slug, string Name, Language DefaultLanguage, bool IsPreview, bool IsPublished, string TimeZoneId,
    string? Phone, string? Email, string? Address, string? City, string? District,
    /// <summary>Yalnızca harita gösterimi açık ve konum varsa dolu.</summary>
    double? Latitude, double? Longitude,
    LocalizedText Tagline, LocalizedText About, LocalizedText SeoTitle, LocalizedText SeoDescription,
    string? LogoUrl, string? CoverUrl,
    IReadOnlyList<PageSectionKey> Sections,
    IReadOnlyList<SocialLinkDto> SocialLinks, IReadOnlyList<PublicGalleryImageDto> Gallery, IReadOnlyList<PublicFaqDto> Faqs,
    IReadOnlyList<PublicDentistDto> Dentists, IReadOnlyList<PublicTreatmentDto> Treatments,
    IReadOnlyList<PublicOpeningHourDto> OpeningHours, DateTime? UpdatedAtUtc);

/// <summary>
/// /klinik/{slug} verisi. Anonim istekte klinik bağlamı yoktur: global tenant filtresi bilinçli olarak atlanır ve
/// HER sorgu açıkça <c>ClinicId == clinic.Id</c> ile süzülür. Yayında olmayan sayfa veya askıdaki klinik → 404.
/// Önizleme (yayında olmasa da) yalnızca o kliniğin yöneticisine, kendi oturumuyla.
/// </summary>
public sealed class PublicPageService(IAppDbContext db, ClinicAccess access, IOptions<AppOptions> app)
{
    public async Task<PublicClinicPageDto> GetPublishedAsync(string slug, CancellationToken ct)
    {
        var s = slug.Trim().ToLowerInvariant();
        var clinic = await db.Clinics.AsNoTracking().FirstOrDefaultAsync(c => c.Slug == s && c.Status == ClinicStatus.Active, ct)
            ?? throw new NotFoundAppException("page.notFound");
        var page = await db.ClinicPages.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(p => p.ClinicId == clinic.Id && p.IsPublished, ct)
            ?? throw new NotFoundAppException("page.notFound");
        return await BuildAsync(clinic, page, preview: false, ct);
    }

    /// <summary>Taslak dahil önizleme: yalnızca kendi kliniğinin yöneticisi (veya süper admin görüntüleme oturumu).</summary>
    public async Task<PublicClinicPageDto> GetPreviewAsync(CancellationToken ct)
    {
        access.EnsureAdmin();
        var clinic = await db.Clinics.AsNoTracking().FirstAsync(c => c.Id == access.ClinicId, ct);
        var page = await db.ClinicPages.AsNoTracking().FirstOrDefaultAsync(ct);
        return await BuildAsync(clinic, page, preview: true, ct);
    }

    private async Task<PublicClinicPageDto> BuildAsync(Domain.Entities.Clinic clinic, Domain.Entities.ClinicPage? page, bool preview, CancellationToken ct)
    {
        var id = clinic.Id;
        var sections = await db.ClinicPageSections.IgnoreQueryFilters().AsNoTracking().Where(x => x.ClinicId == id)
            .OrderBy(x => x.DisplayOrder).ToListAsync(ct);
        var visible = sections.Count > 0
            ? sections.Where(x => x.IsVisible).Select(x => x.Key).ToList()
            : PageService.DefaultSectionOrder.ToList();
        var social = await db.ClinicSocialLinks.IgnoreQueryFilters().AsNoTracking().Where(x => x.ClinicId == id)
            .OrderBy(x => x.DisplayOrder).Select(x => new SocialLinkDto(x.Platform, x.Url)).ToListAsync(ct);
        var gallery = await db.GalleryImages.IgnoreQueryFilters().AsNoTracking().Where(x => x.ClinicId == id)
            .OrderBy(x => x.DisplayOrder).ToListAsync(ct);
        var faqs = await db.Faqs.IgnoreQueryFilters().AsNoTracking().Where(x => x.ClinicId == id && x.IsActive)
            .OrderBy(x => x.DisplayOrder).ToListAsync(ct);
        var dentists = await db.Dentists.IgnoreQueryFilters().AsNoTracking().Where(x => x.ClinicId == id && x.IsActive && x.IsVisibleOnPage)
            .OrderBy(x => x.DisplayOrder).ThenBy(x => x.FullName).ToListAsync(ct);
        var treatments = await db.TreatmentTypes.IgnoreQueryFilters().AsNoTracking().Where(x => x.ClinicId == id && x.IsActive)
            .OrderBy(x => x.DisplayOrder).ThenBy(x => x.CreatedAtUtc).ToListAsync(ct);
        var hours = await db.ClinicOpeningHours.IgnoreQueryFilters().AsNoTracking().Where(x => x.ClinicId == id).ToListAsync(ct);
        var showMap = (page?.ShowMap ?? true) && clinic.Latitude is not null && clinic.Longitude is not null;

        return new PublicClinicPageDto(
            clinic.Slug, clinic.Name, clinic.DefaultLanguage, preview, page?.IsPublished ?? false, clinic.TimeZoneId,
            clinic.Phone, clinic.Email, clinic.Address, clinic.City, clinic.District,
            showMap ? clinic.Latitude : null, showMap ? clinic.Longitude : null,
            Localized.Copy(page?.Tagline ?? new()), Localized.Copy(page?.About ?? new()),
            Localized.Copy(page?.SeoTitle ?? new()), Localized.Copy(page?.SeoDescription ?? new()),
            page?.LogoUrl, page?.CoverUrl, visible, social,
            gallery.Select(g => new PublicGalleryImageDto(g.Url, Localized.Copy(g.Caption))).ToList(),
            faqs.Select(f => new PublicFaqDto(Localized.Copy(f.Question), Localized.Copy(f.Answer))).ToList(),
            dentists.Select(d => new PublicDentistDto(d.Id, d.FullName, d.Title, Localized.Copy(d.Specialty), Localized.Copy(d.Education),
                Localized.Copy(d.Bio), d.ExperienceYears, d.PhotoUrl)).ToList(),
            treatments.Select(t => new PublicTreatmentDto(t.Id, Localized.Copy(t.Name), Localized.Copy(t.Description), t.DurationMinutes, t.IsMultiSession,
                t.IsOnlineBookable && !t.IsEmergencyType)).ToList(),
            Enum.GetValues<DayOfWeek>().OrderBy(d => ((int)d + 6) % 7).Select(day =>
            {
                var h = hours.FirstOrDefault(x => x.DayOfWeek == day);
                return h is null ? new PublicOpeningHourDto(day, null, null, true) : new PublicOpeningHourDto(day, h.Open, h.Close, h.IsClosed);
            }).ToList(),
            page?.UpdatedAtUtc);
    }

    /// <summary>Yayındaki tüm klinik sayfaları; TR ve EN adresleri hreflang ile.</summary>
    public async Task<string> SitemapAsync(CancellationToken ct)
    {
        var baseUrl = app.Value.PublicWebUrl.TrimEnd('/');
        var items = await (from p in db.ClinicPages.IgnoreQueryFilters().AsNoTracking()
                           join c in db.Clinics.AsNoTracking() on p.ClinicId equals c.Id
                           where p.IsPublished && c.Status == ClinicStatus.Active
                           orderby c.Slug
                           select new { c.Slug, p.UpdatedAtUtc }).ToListAsync(ct);
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        sb.Append("<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\" xmlns:xhtml=\"http://www.w3.org/1999/xhtml\">\n");
        foreach (var i in items)
        {
            var tr = $"{baseUrl}/klinik/{Uri.EscapeDataString(i.Slug)}";
            var en = tr + "?lang=en";
            foreach (var loc in new[] { tr, en })
            {
                sb.Append("  <url>\n");
                sb.Append($"    <loc>{System.Security.SecurityElement.Escape(loc)}</loc>\n");
                sb.Append($"    <lastmod>{i.UpdatedAtUtc:yyyy-MM-dd}</lastmod>\n");
                sb.Append($"    <xhtml:link rel=\"alternate\" hreflang=\"tr\" href=\"{System.Security.SecurityElement.Escape(tr)}\"/>\n");
                sb.Append($"    <xhtml:link rel=\"alternate\" hreflang=\"en\" href=\"{System.Security.SecurityElement.Escape(en)}\"/>\n");
                sb.Append("  </url>\n");
            }
        }
        sb.Append("</urlset>\n");
        return sb.ToString();
    }
}
