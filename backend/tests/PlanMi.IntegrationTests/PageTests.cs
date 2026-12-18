using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace PlanMi.IntegrationTests;

[Collection(ApiCollection.Name)]
public class PageTests(PlanMiFactory f)
{
    private readonly TestApi _api = new(f);

    // En küçük geçerli PNG imzası + birkaç bayt; içerik doğrulaması yalnızca imzaya bakar.
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, 0x4A, 0x46];

    private static Task<HttpResponseMessage> Upload(HttpClient c, string url, byte[] bytes, string contentType, string fileName = "x.png",
        string? captionTr = null)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        if (captionTr is not null) form.Add(new StringContent(captionTr), "captionTr");
        return c.PostAsync(url, form);
    }

    private async Task<HttpClient> Admin()
    {
        var (_, email, pw) = await _api.CreateClinicWithAdmin();
        return await _api.As(email, pw);
    }

    [Fact]
    public async Task Page_defaults_update_and_publish_requires_about_phone_and_address()
    {
        var admin = await Admin();
        var page = await (await admin.GetAsync("/api/v1/clinic/page")).ReadAs<JsonElement>();
        Assert.False(page.GetProperty("isPublished").GetBoolean());
        Assert.Equal(["About", "Treatments", "Dentists", "Gallery", "Faq", "OpeningHours", "Contact"],
            page.GetProperty("sections").EnumerateArray().Select(s => s.GetProperty("key").GetString()));
        Assert.Contains("page.aboutRequired", page.GetProperty("publishBlockers").EnumerateArray().Select(x => x.GetString()));

        // Uzunluk sınırı (SEO başlığı 70)
        var res = await admin.PutJson("/api/v1/clinic/page", new { seoTitle = new { tr = new string('a', 71) }, showMap = true });
        Assert.Equal("validation.tooLong", await res.ErrorCode());

        res = await admin.PostJson("/api/v1/clinic/page/publish", new { publish = true });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal("page.aboutRequired", await res.ErrorCode());

        res = await admin.PutJson("/api/v1/clinic/page", new
        {
            tagline = new { tr = "Aile diş kliniği", en = "Family dental clinic" },
            about = new { tr = "  Kadıköy'de 2010'dan beri hizmet veriyoruz.  ", en = "Serving Kadıköy since 2010." },
            seoTitle = new { tr = "Gülüş Diş Kliniği" }, showMap = false,
        });
        var updated = await res.ReadAs<JsonElement>();
        Assert.Equal("Kadıköy'de 2010'dan beri hizmet veriyoruz.", updated.GetProperty("about").GetProperty("tr").GetString());
        Assert.False(updated.GetProperty("showMap").GetBoolean());
        Assert.Equal(["page.phoneRequired", "page.addressRequired"], updated.GetProperty("publishBlockers").EnumerateArray().Select(x => x.GetString()));

        var s = await (await admin.GetAsync("/api/v1/clinic/settings")).ReadAs<JsonElement>();
        Assert.Equal(HttpStatusCode.OK, (await admin.PutJson("/api/v1/clinic/settings", new
        {
            name = s.GetProperty("name").GetString(), defaultLanguage = "Tr", phone = "0216 000 00 00", address = "Moda Cd. 1",
            slotStepMinutes = 15, onlineBookingAutoConfirm = true, patientChangeDeadlineHours = 24, reminder2hEnabled = true,
            patientDataRetentionMonths = 120, complaintRetentionDays = 365,
        })).StatusCode);
        var published = await (await admin.PostJson("/api/v1/clinic/page/publish", new { publish = true })).ReadAs<JsonElement>();
        Assert.True(published.GetProperty("isPublished").GetBoolean());
        Assert.Equal(JsonValueKind.String, published.GetProperty("publishedAtUtc").ValueKind);
        var unpublished = await (await admin.PostJson("/api/v1/clinic/page/publish", new { publish = false })).ReadAs<JsonElement>();
        Assert.False(unpublished.GetProperty("isPublished").GetBoolean());
    }

    [Fact]
    public async Task Sections_must_list_every_section_once()
    {
        var admin = await Admin();
        var res = await admin.PutJson("/api/v1/clinic/page/sections", new { sections = new[] { new { key = "About", isVisible = true } } });
        Assert.Equal("reorder.mismatch", await res.ErrorCode());
        var order = new[] { "Dentists", "About", "Treatments", "Faq", "Gallery", "Contact", "OpeningHours" };
        var page = await (await admin.PutJson("/api/v1/clinic/page/sections",
            new { sections = order.Select(k => new { key = k, isVisible = k != "Gallery" }) })).ReadAs<JsonElement>();
        var sections = page.GetProperty("sections").EnumerateArray().ToList();
        Assert.Equal(order, sections.Select(x => x.GetProperty("key").GetString()));
        Assert.False(sections.Single(x => x.GetProperty("key").GetString() == "Gallery").GetProperty("isVisible").GetBoolean());
        var dup = order.Take(6).Append("About");
        Assert.Equal("reorder.mismatch", await (await admin.PutJson("/api/v1/clinic/page/sections",
            new { sections = dup.Select(k => new { key = k, isVisible = true }) })).ErrorCode());
    }

    [Theory]
    [InlineData("Instagram", "instagram.com/gulusdis", true)]
    [InlineData("Instagram", "https://www.instagram.com/gulusdis", true)]
    [InlineData("Instagram", "https://instagram.com.evil.example/x", false)]
    [InlineData("Facebook", "http://facebook.com/gulus", false)] // sosyal platformlarda yalnızca https
    [InlineData("Website", "http://gulusdis.com.tr", true)]
    [InlineData("Website", "javascript:alert(1)", false)]
    [InlineData("Website", "https://user:pass@gulusdis.com.tr", false)]
    [InlineData("YouTube", "https://youtu.be/abc", true)]
    public async Task Social_links_are_validated_by_scheme_and_platform_host(string platform, string url, bool ok)
    {
        var admin = await Admin();
        var res = await admin.PutJson("/api/v1/clinic/page/social-links", new { links = new[] { new { platform, url } } });
        if (ok) Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        else Assert.Equal("social.invalidUrl", await res.ErrorCode());
    }

    [Fact]
    public async Task Social_links_replace_list_and_reject_duplicate_platform()
    {
        var admin = await Admin();
        var res = await admin.PutJson("/api/v1/clinic/page/social-links", new
        {
            links = new[] { new { platform = "Instagram", url = "instagram.com/a" }, new { platform = "Instagram", url = "instagram.com/b" } },
        });
        Assert.Equal("social.duplicatePlatform", await res.ErrorCode());
        await admin.PutJson("/api/v1/clinic/page/social-links", new { links = new[] { new { platform = "Instagram", url = "instagram.com/a" } } });
        var page = await (await admin.PutJson("/api/v1/clinic/page/social-links", new
        {
            links = new[] { new { platform = "Website", url = "https://gulus.example" }, new { platform = "X", url = "https://x.com/gulus" } },
        })).ReadAs<JsonElement>();
        Assert.Equal(["Website", "X"], page.GetProperty("socialLinks").EnumerateArray().Select(l => l.GetProperty("platform").GetString()));
        Assert.Equal("https://x.com/gulus", page.GetProperty("socialLinks")[1].GetProperty("url").GetString());
        Assert.Equal("https://gulus.example", page.GetProperty("socialLinks")[0].GetProperty("url").GetString()); // sonda "/" eklenmez
    }

    [Fact]
    public async Task Images_are_checked_by_content_signature_not_declared_type()
    {
        var admin = await Admin();
        // PNG olduğunu iddia eden HTML/SVG içeriği reddedilir.
        var fake = "<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>"u8.ToArray();
        Assert.Equal("file.invalidType", await (await Upload(admin, "/api/v1/clinic/page/logo", fake, "image/png")).ErrorCode());
        Assert.Equal("file.invalidType", await (await Upload(admin, "/api/v1/clinic/page/gallery", fake, "image/svg+xml", "x.svg")).ErrorCode());
        // Bildirilen tür yanlış olsa da gerçek JPEG kabul edilir ve .jpg olarak saklanır.
        var page = await (await Upload(admin, "/api/v1/clinic/page/logo", Jpeg, "application/octet-stream", "logo.bin")).ReadAs<JsonElement>();
        Assert.EndsWith(".jpg", page.GetProperty("logoUrl").GetString());
        // Boyut sınırı (2 MB)
        var big = new byte[2 * 1024 * 1024 + 10];
        Png.CopyTo(big, 0);
        Assert.Equal("file.tooLarge", await (await Upload(admin, "/api/v1/clinic/page/cover", big, "image/png")).ErrorCode());
        page = await (await admin.DeleteAsync("/api/v1/clinic/page/logo")).ReadAs<JsonElement>();
        Assert.Equal(JsonValueKind.Null, page.GetProperty("logoUrl").ValueKind);
        // Hekim fotoğrafı da aynı kurala tabi.
        var dentist = await (await admin.PostJson("/api/v1/clinic/dentists", new { fullName = "Dt. Foto", isBookableOnline = true, isVisibleOnPage = true, isActive = true }))
            .ReadAs<JsonElement>();
        Assert.Equal("file.invalidType", await (await Upload(admin, $"/api/v1/clinic/dentists/{dentist.GetProperty("id").GetGuid()}/photo", fake, "image/png")).ErrorCode());
    }

    [Fact]
    public async Task Gallery_add_caption_reorder_delete()
    {
        var admin = await Admin();
        await Upload(admin, "/api/v1/clinic/page/gallery", Png, "image/png", captionTr: "Bekleme salonu");
        await Upload(admin, "/api/v1/clinic/page/gallery", Jpeg, "image/jpeg", captionTr: "Muayene odası");
        var page = await (await Upload(admin, "/api/v1/clinic/page/gallery", Png, "image/png", captionTr: "Resepsiyon")).ReadAs<JsonElement>();
        var ids = page.GetProperty("gallery").EnumerateArray().Select(g => g.GetProperty("id").GetGuid()).ToList();
        Assert.Equal(3, ids.Count);

        page = await (await admin.PutJson($"/api/v1/clinic/page/gallery/{ids[0]}", new { caption = new { tr = "Bekleme alanı", en = "Waiting area" } })).ReadAs<JsonElement>();
        Assert.Equal("Waiting area", page.GetProperty("gallery")[0].GetProperty("caption").GetProperty("en").GetString());

        Assert.Equal("reorder.mismatch", await (await admin.PutJson("/api/v1/clinic/page/gallery/order", new { ids = new[] { ids[2], ids[0] } })).ErrorCode());
        page = await (await admin.PutJson("/api/v1/clinic/page/gallery/order", new { ids = new[] { ids[2], ids[0], ids[1] } })).ReadAs<JsonElement>();
        Assert.Equal("Resepsiyon", page.GetProperty("gallery")[0].GetProperty("caption").GetProperty("tr").GetString());

        page = await (await admin.DeleteAsync($"/api/v1/clinic/page/gallery/{ids[1]}")).ReadAs<JsonElement>();
        Assert.Equal(2, page.GetProperty("gallery").GetArrayLength());
    }

    [Fact]
    public async Task Faq_requires_answer_in_each_question_language_and_can_be_reordered()
    {
        var admin = await Admin();
        Assert.Equal("validation.required", await (await admin.PostJson("/api/v1/clinic/page/faqs",
            new { question = new { tr = "Otopark var mı?" } })).ErrorCode());
        Assert.Equal("faq.languageMismatch", await (await admin.PostJson("/api/v1/clinic/page/faqs",
            new { question = new { tr = "Otopark var mı?", en = "Is there parking?" }, answer = new { tr = "Evet." } })).ErrorCode());
        await admin.PostJson("/api/v1/clinic/page/faqs", new { question = new { tr = "Otopark var mı?" }, answer = new { tr = "Evet, binanın önünde." } });
        var page = await (await admin.PostJson("/api/v1/clinic/page/faqs",
            new { question = new { tr = "Kartla ödeme?" }, answer = new { tr = "Evet." }, isActive = false })).ReadAs<JsonElement>();
        var ids = page.GetProperty("faqs").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
        Assert.False(page.GetProperty("faqs")[1].GetProperty("isActive").GetBoolean());
        page = await (await admin.PutJson("/api/v1/clinic/page/faqs/order", new { ids = new[] { ids[1], ids[0] } })).ReadAs<JsonElement>();
        Assert.Equal("Kartla ödeme?", page.GetProperty("faqs")[0].GetProperty("question").GetProperty("tr").GetString());
        page = await (await admin.DeleteAsync($"/api/v1/clinic/page/faqs/{ids[0]}")).ReadAs<JsonElement>();
        Assert.Single(page.GetProperty("faqs").EnumerateArray());
    }

    [Fact]
    public async Task Only_admin_writes_and_other_clinics_cannot_touch_page_items()
    {
        var admin = await Admin();
        var page = await (await Upload(admin, "/api/v1/clinic/page/gallery", Png, "image/png")).ReadAs<JsonElement>();
        var imageId = page.GetProperty("gallery")[0].GetProperty("id").GetGuid();
        page = await (await admin.PostJson("/api/v1/clinic/page/faqs", new { question = new { tr = "S?" }, answer = new { tr = "C." } })).ReadAs<JsonElement>();
        var faqId = page.GetProperty("faqs")[0].GetProperty("id").GetGuid();

        foreach (var role in new[] { "Receptionist", "Dentist" })
        {
            var u = await _api.CreateStaff(admin, role);
            var c = await _api.As(u.Email, u.Password);
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/v1/clinic/page")).StatusCode); // okuyabilir
            Assert.Equal(HttpStatusCode.Forbidden, (await c.PutJson("/api/v1/clinic/page", new { showMap = true })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.DeleteAsync($"/api/v1/clinic/page/gallery/{imageId}")).StatusCode);
        }

        var other = await Admin();
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"/api/v1/clinic/page/gallery/{imageId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutJson($"/api/v1/clinic/page/faqs/{faqId}", new { question = new { tr = "X?" }, answer = new { tr = "Y." } })).StatusCode);
        var otherPage = await (await other.GetAsync("/api/v1/clinic/page")).ReadAs<JsonElement>();
        Assert.Equal(0, otherPage.GetProperty("gallery").GetArrayLength());
        Assert.Equal(0, otherPage.GetProperty("faqs").GetArrayLength());
        // Başka kliniğin öğesi sıralama listesine eklenemez.
        Assert.Equal("reorder.mismatch", await (await other.PutJson("/api/v1/clinic/page/faqs/order", new { ids = new[] { faqId } })).ErrorCode());
    }
}
