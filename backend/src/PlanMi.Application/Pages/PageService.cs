using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Clinics;
using PlanMi.Application.Common;
using PlanMi.Domain.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Pages;

public sealed record PageSectionDto(PageSectionKey Key, bool IsVisible);
public sealed record SocialLinkDto(SocialPlatform Platform, string Url);
public sealed record GalleryImageDto(Guid Id, string Url, LocalizedText Caption);
public sealed record FaqDto(Guid Id, LocalizedText Question, LocalizedText Answer, bool IsActive);

public sealed record PageDto(
    string Slug, bool IsPublished, DateTime? PublishedAtUtc, DateTime? UpdatedAtUtc,
    LocalizedText Tagline, LocalizedText About, LocalizedText SeoTitle, LocalizedText SeoDescription,
    string? LogoUrl, string? CoverUrl, bool ShowMap, bool HasLocation,
    IReadOnlyList<PageSectionDto> Sections, IReadOnlyList<SocialLinkDto> SocialLinks,
    IReadOnlyList<GalleryImageDto> Gallery, IReadOnlyList<FaqDto> Faqs,
    /// <summary>Yayına engel eksikler (hata kodları); boşsa yayınlanabilir.</summary>
    IReadOnlyList<string> PublishBlockers);

public sealed record SavePageRequest(LocalizedText? Tagline, LocalizedText? About, LocalizedText? SeoTitle,
    LocalizedText? SeoDescription, bool ShowMap);
public sealed record SaveSectionsRequest(IReadOnlyList<PageSectionDto> Sections);
public sealed record SaveSocialLinksRequest(IReadOnlyList<SocialLinkDto> Links);
public sealed record SaveFaqRequest(LocalizedText? Question, LocalizedText? Answer, bool IsActive = true);
public sealed record SaveCaptionRequest(LocalizedText? Caption);
public sealed record PublishRequest(bool Publish);

public enum PageImageKind { Logo, Cover }

/// <summary>
/// Tanıtım sayfası düzenleyicisi (yalnızca klinik yöneticisi yazar; personel okuyabilir).
/// Yayındaki sayfada yapılan değişiklik hemen yayına girer; AI taslakları ayrı tutulur ve onaysız uygulanmaz (3.7).
/// </summary>
public sealed class PageService(IAppDbContext db, ClinicAccess access, IFileStorage storage, IAuditLogger audit,
    IClock clock, ILogger<PageService> log)
{
    public const int MaxGalleryImages = 30;
    public const int MaxFaqs = 50;

    public static readonly PageSectionKey[] DefaultSectionOrder =
    [
        PageSectionKey.About, PageSectionKey.Treatments, PageSectionKey.Dentists, PageSectionKey.Gallery,
        PageSectionKey.Faq, PageSectionKey.OpeningHours, PageSectionKey.Contact,
    ];

    /// <summary>Platform → izin verilen alan adları (alt alan adları dahil). Website her alan adını kabul eder.</summary>
    private static readonly Dictionary<SocialPlatform, string[]> SocialHosts = new()
    {
        [SocialPlatform.Instagram] = ["instagram.com"],
        [SocialPlatform.Facebook] = ["facebook.com", "fb.com"],
        [SocialPlatform.X] = ["x.com", "twitter.com"],
        [SocialPlatform.YouTube] = ["youtube.com", "youtu.be"],
        [SocialPlatform.LinkedIn] = ["linkedin.com"],
        [SocialPlatform.TikTok] = ["tiktok.com"],
    };

    public async Task<PageDto> GetAsync(CancellationToken ct)
    {
        var clinic = await db.Clinics.AsNoTracking().FirstAsync(c => c.Id == access.ClinicId, ct);
        var page = await db.ClinicPages.AsNoTracking().FirstOrDefaultAsync(ct);
        return await ToDtoAsync(clinic, page, ct);
    }

    public async Task<PageDto> UpdateAsync(SavePageRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        var page = await EnsurePageAsync(ct);
        page.Tagline = Localized.Clean(r.Tagline, "tagline", 160);
        page.About = Localized.Clean(r.About, "about", 4000);
        page.SeoTitle = Localized.Clean(r.SeoTitle, "seoTitle", 70);
        page.SeoDescription = Localized.Clean(r.SeoDescription, "seoDescription", 160);
        page.ShowMap = r.ShowMap;
        return await SaveAsync(page, ct);
    }

    /// <summary>Bölümlerin sırası ve görünürlüğü: tüm bölümler, her biri bir kez.</summary>
    public async Task<PageDto> SetSectionsAsync(SaveSectionsRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        var keys = r.Sections?.Select(s => s.Key).ToList() ?? [];
        if (keys.Count != DefaultSectionOrder.Length || keys.Distinct().Count() != keys.Count || keys.Any(k => !DefaultSectionOrder.Contains(k)))
            throw new ValidationAppException("reorder.mismatch");
        var page = await EnsurePageAsync(ct);
        var existing = await db.ClinicPageSections.ToListAsync(ct);
        for (var i = 0; i < r.Sections!.Count; i++)
        {
            var item = r.Sections[i];
            var s = existing.FirstOrDefault(x => x.Key == item.Key);
            if (s is null) { s = new ClinicPageSection { Key = item.Key }; db.ClinicPageSections.Add(s); }
            s.IsVisible = item.IsVisible;
            s.DisplayOrder = i;
        }
        return await SaveAsync(page, ct);
    }

    public async Task<PageDto> SetSocialLinksAsync(SaveSocialLinksRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        var links = r.Links ?? [];
        if (links.Count > 10) throw new ValidationAppException("validation.tooMany");
        if (links.Select(l => l.Platform).Distinct().Count() != links.Count) throw new ValidationAppException("social.duplicatePlatform");
        var cleaned = links.Select((l, i) => new ClinicSocialLink { Platform = l.Platform, Url = SocialUrl(l.Platform, l.Url, i), DisplayOrder = i }).ToList();
        var page = await EnsurePageAsync(ct);
        db.ClinicSocialLinks.RemoveRange(await db.ClinicSocialLinks.ToListAsync(ct));
        db.ClinicSocialLinks.AddRange(cleaned);
        return await SaveAsync(page, ct);
    }

    /// <summary>Yalnızca http(s), kullanıcı bilgisi içermeyen mutlak adres; sosyal platformlarda alan adı platformla eşleşmeli.</summary>
    public static string SocialUrl(SocialPlatform platform, string? raw, int index = 0)
    {
        var field = $"links[{index}].url";
        var v = Validate.Required(raw, field, 300);
        if (!v.Contains("://")) v = "https://" + v;
        var invalid = new ValidationAppException("social.invalidUrl", "Invalid social url",
            new Dictionary<string, string[]> { [field] = ["social.invalidUrl"] });
        if (!Uri.TryCreate(v, UriKind.Absolute, out var uri) || !string.IsNullOrEmpty(uri.UserInfo) || uri.Host.Length == 0
            || !uri.Host.Contains('.'))
            throw invalid;
        var https = uri.Scheme == Uri.UriSchemeHttps;
        if (!(https || (platform == SocialPlatform.Website && uri.Scheme == Uri.UriSchemeHttp))) throw invalid;
        if (SocialHosts.TryGetValue(platform, out var hosts))
        {
            var host = uri.Host.ToLowerInvariant();
            if (!hosts.Any(h => host == h || host.EndsWith("." + h, StringComparison.Ordinal))) throw invalid;
        }
        // Kullanıcı yol yazmadıysa Uri'nin eklediği sondaki "/" atılır (gulus.example → https://gulus.example).
        var result = uri.ToString();
        return uri.AbsolutePath == "/" && !v.TrimEnd().EndsWith('/') && uri.Query.Length == 0 && uri.Fragment.Length == 0
            ? result.TrimEnd('/') : result;
    }

    // ---------------- Logo / kapak ----------------

    public async Task<PageDto> SetImageAsync(PageImageKind kind, Stream content, long length, CancellationToken ct)
    {
        access.EnsureAdmin();
        var img = await ImageUpload.ReadAsync(content, length, ct);
        var page = await EnsurePageAsync(ct);
        var path = $"clinics/{access.ClinicId}/page/{kind.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}.{img.Extension}";
        var url = await storage.SaveAsync(path, new MemoryStream(img.Bytes), img.ContentType, ct);
        var old = kind == PageImageKind.Logo ? page.LogoPath : page.CoverPath;
        if (kind == PageImageKind.Logo) { page.LogoUrl = url; page.LogoPath = path; }
        else { page.CoverUrl = url; page.CoverPath = path; }
        var dto = await SaveAsync(page, ct);
        await DeleteFileAsync(old, ct);
        return dto;
    }

    public async Task<PageDto> RemoveImageAsync(PageImageKind kind, CancellationToken ct)
    {
        access.EnsureAdmin();
        var page = await EnsurePageAsync(ct);
        var old = kind == PageImageKind.Logo ? page.LogoPath : page.CoverPath;
        if (kind == PageImageKind.Logo) { page.LogoUrl = null; page.LogoPath = null; }
        else { page.CoverUrl = null; page.CoverPath = null; }
        var dto = await SaveAsync(page, ct);
        await DeleteFileAsync(old, ct);
        return dto;
    }

    // ---------------- Galeri ----------------

    public async Task<PageDto> AddGalleryImageAsync(Stream content, long length, LocalizedText? caption, CancellationToken ct)
    {
        access.EnsureAdmin();
        var cleanCaption = Localized.Clean(caption, "caption", 200);
        var count = await db.GalleryImages.CountAsync(ct);
        if (count >= MaxGalleryImages) throw new ValidationAppException("gallery.limit");
        var img = await ImageUpload.ReadAsync(content, length, ct);
        var page = await EnsurePageAsync(ct);
        var path = $"clinics/{access.ClinicId}/gallery/{Guid.NewGuid():N}.{img.Extension}";
        var url = await storage.SaveAsync(path, new MemoryStream(img.Bytes), img.ContentType, ct);
        var max = await db.GalleryImages.Select(g => (int?)g.DisplayOrder).MaxAsync(ct) ?? -1;
        db.GalleryImages.Add(new GalleryImage { Url = url, StoragePath = path, Caption = cleanCaption, DisplayOrder = max + 1 });
        return await SaveAsync(page, ct);
    }

    public async Task<PageDto> UpdateGalleryImageAsync(Guid id, SaveCaptionRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        var g = await db.GalleryImages.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundAppException("gallery.notFound");
        g.Caption = Localized.Clean(r.Caption, "caption", 200);
        return await SaveAsync(await EnsurePageAsync(ct), ct);
    }

    public async Task<PageDto> DeleteGalleryImageAsync(Guid id, CancellationToken ct)
    {
        access.EnsureAdmin();
        var g = await db.GalleryImages.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundAppException("gallery.notFound");
        db.GalleryImages.Remove(g);
        var dto = await SaveAsync(await EnsurePageAsync(ct), ct);
        await DeleteFileAsync(g.StoragePath, ct);
        return dto;
    }

    public async Task<PageDto> ReorderGalleryAsync(ReorderRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        var items = await db.GalleryImages.ToListAsync(ct);
        Reorder.Apply(items, r.Ids, g => g.Id, (g, i) => g.DisplayOrder = i);
        return await SaveAsync(await EnsurePageAsync(ct), ct);
    }

    // ---------------- SSS ----------------

    public async Task<PageDto> AddFaqAsync(SaveFaqRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        if (await db.Faqs.CountAsync(ct) >= MaxFaqs) throw new ValidationAppException("faq.limit");
        var max = await db.Faqs.Select(f => (int?)f.DisplayOrder).MaxAsync(ct) ?? -1;
        var f = new Faq { DisplayOrder = max + 1 };
        ApplyFaq(f, r);
        db.Faqs.Add(f);
        return await SaveAsync(await EnsurePageAsync(ct), ct);
    }

    public async Task<PageDto> UpdateFaqAsync(Guid id, SaveFaqRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        var f = await db.Faqs.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundAppException("faq.notFound");
        ApplyFaq(f, r);
        return await SaveAsync(await EnsurePageAsync(ct), ct);
    }

    public async Task<PageDto> DeleteFaqAsync(Guid id, CancellationToken ct)
    {
        access.EnsureAdmin();
        var f = await db.Faqs.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundAppException("faq.notFound");
        db.Faqs.Remove(f);
        return await SaveAsync(await EnsurePageAsync(ct), ct);
    }

    public async Task<PageDto> ReorderFaqsAsync(ReorderRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        var items = await db.Faqs.ToListAsync(ct);
        Reorder.Apply(items, r.Ids, f => f.Id, (f, i) => f.DisplayOrder = i);
        return await SaveAsync(await EnsurePageAsync(ct), ct);
    }

    private static void ApplyFaq(Faq f, SaveFaqRequest r)
    {
        f.Question = Localized.Clean(r.Question, "question", 300, required: true);
        f.Answer = Localized.Clean(r.Answer, "answer", 2000, required: true);
        // Her dolu soru dilinde cevap da olmalı (yarım çeviri herkese açık sayfada boş cevap göstermesin).
        if ((f.Question.Tr is null) != (f.Answer.Tr is null) || (f.Question.En is null) != (f.Answer.En is null))
            throw new ValidationAppException("faq.languageMismatch");
        f.IsActive = r.IsActive;
    }

    // ---------------- Yayın ----------------

    public async Task<PageDto> PublishAsync(PublishRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        var page = await EnsurePageAsync(ct);
        if (r.Publish)
        {
            var clinic = await db.Clinics.AsNoTracking().FirstAsync(c => c.Id == access.ClinicId, ct);
            var blockers = PublishBlockers(clinic, page);
            if (blockers.Count > 0)
                throw new ValidationAppException(blockers[0], "Page cannot be published",
                    new Dictionary<string, string[]> { ["publish"] = blockers.ToArray() });
            if (!page.IsPublished) page.PublishedAtUtc = clock.UtcNow;
        }
        page.IsPublished = r.Publish;
        audit.Add(r.Publish ? "page.publish" : "page.unpublish", nameof(ClinicPage), page.Id.ToString());
        return await SaveAsync(page, ct);
    }

    /// <summary>Yayın için asgari içerik: Türkçe tanıtım metni, klinik telefonu ve adresi.</summary>
    public static List<string> PublishBlockers(Clinic clinic, ClinicPage? page)
    {
        var list = new List<string>();
        if (string.IsNullOrWhiteSpace(page?.About.Tr)) list.Add("page.aboutRequired");
        if (string.IsNullOrWhiteSpace(clinic.Phone)) list.Add("page.phoneRequired");
        if (string.IsNullOrWhiteSpace(clinic.Address)) list.Add("page.addressRequired");
        return list;
    }

    // ---------------- Yardımcılar ----------------

    private async Task<ClinicPage> EnsurePageAsync(CancellationToken ct)
    {
        var page = await db.ClinicPages.FirstOrDefaultAsync(ct);
        if (page is not null) return page;
        page = new ClinicPage();
        db.ClinicPages.Add(page);
        if (!await db.ClinicPageSections.AnyAsync(ct))
            for (var i = 0; i < DefaultSectionOrder.Length; i++)
                db.ClinicPageSections.Add(new ClinicPageSection { Key = DefaultSectionOrder[i], DisplayOrder = i });
        // Hemen kaydedilir: sonraki sorgular (bölümler, sıralama) varsayılan kayıtları veritabanında görür.
        page.UpdatedAtUtc = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return page;
    }

    private async Task<PageDto> SaveAsync(ClinicPage page, CancellationToken ct)
    {
        page.UpdatedAtUtc = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        var clinic = await db.Clinics.AsNoTracking().FirstAsync(c => c.Id == access.ClinicId, ct);
        return await ToDtoAsync(clinic, page, ct);
    }

    private async Task DeleteFileAsync(string? path, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(path)) return;
        try { await storage.DeleteAsync(path, ct); }
        catch (Exception ex) { log.LogWarning(ex, "Eski görsel silinemedi: {Path}", path); } // kayıt zaten güncel; dosya artık kullanılmıyor
    }

    private async Task<PageDto> ToDtoAsync(Clinic clinic, ClinicPage? page, CancellationToken ct)
    {
        var sections = await db.ClinicPageSections.AsNoTracking().OrderBy(s => s.DisplayOrder).ToListAsync(ct);
        var sectionDtos = sections.Count > 0
            ? sections.Select(s => new PageSectionDto(s.Key, s.IsVisible)).ToList()
            : DefaultSectionOrder.Select(k => new PageSectionDto(k, true)).ToList();
        var social = await db.ClinicSocialLinks.AsNoTracking().OrderBy(s => s.DisplayOrder).Select(s => new SocialLinkDto(s.Platform, s.Url)).ToListAsync(ct);
        var gallery = await db.GalleryImages.AsNoTracking().OrderBy(g => g.DisplayOrder).ToListAsync(ct);
        var faqs = await db.Faqs.AsNoTracking().OrderBy(f => f.DisplayOrder).ToListAsync(ct);
        return new PageDto(
            clinic.Slug, page?.IsPublished ?? false, page?.PublishedAtUtc, page?.UpdatedAtUtc,
            Localized.Copy(page?.Tagline ?? new()), Localized.Copy(page?.About ?? new()),
            Localized.Copy(page?.SeoTitle ?? new()), Localized.Copy(page?.SeoDescription ?? new()),
            page?.LogoUrl, page?.CoverUrl, page?.ShowMap ?? true, clinic.Latitude is not null && clinic.Longitude is not null,
            sectionDtos, social,
            gallery.Select(g => new GalleryImageDto(g.Id, g.Url, Localized.Copy(g.Caption))).ToList(),
            faqs.Select(f => new FaqDto(f.Id, Localized.Copy(f.Question), Localized.Copy(f.Answer), f.IsActive)).ToList(),
            PublishBlockers(clinic, page));
    }
}
