using System.Net;
using System.Text.Json;

namespace PlanMi.IntegrationTests;

[Collection(ApiCollection.Name)]
public class PublicPageTests(PlanMiFactory f)
{
    private readonly TestApi _api = new(f);

    private sealed record Clinic(Guid Id, HttpClient Admin, string Slug);

    /// <summary>Yayınlanabilir içerikle klinik: telefon/adres/konum, Hakkımızda, iki hekim (biri gizli), fiyatlı tedavi, SSS.</summary>
    private async Task<Clinic> Setup(bool publish = true, bool showMap = true)
    {
        var (id, email, pw) = await _api.CreateClinicWithAdmin();
        var admin = await _api.As(email, pw);
        var s = await (await admin.GetAsync("/api/v1/clinic/settings")).ReadAs<JsonElement>();
        Assert.Equal(HttpStatusCode.OK, (await admin.PutJson("/api/v1/clinic/settings", new
        {
            name = s.GetProperty("name").GetString(), defaultLanguage = "Tr", phone = "0216 000 00 00", email = "info@gulus.example",
            address = "Moda Cd. 1", city = "İstanbul", district = "Kadıköy", latitude = 40.98, longitude = 29.03,
            slotStepMinutes = 15, onlineBookingAutoConfirm = true, patientChangeDeadlineHours = 24, reminder2hEnabled = true,
            patientDataRetentionMonths = 120, complaintRetentionDays = 365,
        })).StatusCode);
        await admin.PutJson("/api/v1/clinic/page", new { about = new { tr = "Hakkımızda metni", en = "About text" }, showMap });
        await admin.PostJson("/api/v1/clinic/dentists", new { fullName = "Dt. Görünür", isBookableOnline = true, isVisibleOnPage = true, isActive = true });
        await admin.PostJson("/api/v1/clinic/dentists", new { fullName = "Dt. Gizli", isBookableOnline = true, isVisibleOnPage = false, isActive = true });
        await admin.PostJson("/api/v1/clinic/treatment-types", new
        {
            name = new { tr = "Diş beyazlatma" }, description = new { tr = "Açıklama" }, durationMinutes = 60, isOnlineBookable = true,
            isActive = true, displayOrder = 20, price = 4500m,
        });
        await admin.PostJson("/api/v1/clinic/page/faqs", new { question = new { tr = "Açık soru?" }, answer = new { tr = "Evet." } });
        await admin.PostJson("/api/v1/clinic/page/faqs", new { question = new { tr = "Pasif soru?" }, answer = new { tr = "Hayır." }, isActive = false });
        if (publish) Assert.Equal(HttpStatusCode.OK, (await admin.PostJson("/api/v1/clinic/page/publish", new { publish = true })).StatusCode);
        return new Clinic(id, admin, s.GetProperty("slug").GetString()!);
    }

    [Fact]
    public async Task Published_page_is_public_and_exposes_no_internal_fields()
    {
        var c = await Setup();
        var res = await _api.Anon().GetAsync($"/api/v1/public/clinics/{c.Slug}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("no-cache", res.Headers.CacheControl?.ToString()); // değişiklik hemen yayına girer
        var raw = await res.Content.ReadAsStringAsync();
        // Yönetmelik + KVKK: fiyat, hesap bağlantısı, iç ayarlar, notlar herkese açık yanıtta yok.
        foreach (var forbidden in new[] { "price", "userId", "isBookableOnline", "isVisibleOnPage", "isActive", "retention", "autoConfirm", "note", "complaint" })
            Assert.DoesNotContain($"\"{forbidden}", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@":\s*4500(\.0+)?\b", raw); // sayı değeri olarak (Guid içinde "4500" geçebilir)

        var p = JsonDocument.Parse(raw).RootElement;
        Assert.False(p.GetProperty("isPreview").GetBoolean());
        Assert.Equal("Hakkımızda metni", p.GetProperty("about").GetProperty("tr").GetString());
        Assert.Equal(["Dt. Görünür"], p.GetProperty("dentists").EnumerateArray().Select(d => d.GetProperty("fullName").GetString()));
        Assert.Equal(["Açık soru?"], p.GetProperty("faqs").EnumerateArray().Select(q => q.GetProperty("question").GetProperty("tr").GetString()));
        Assert.Contains("Diş beyazlatma", p.GetProperty("treatments").EnumerateArray().Select(t => t.GetProperty("name").GetProperty("tr").GetString()));
        // Acil tedavi türü online alınamaz (kayıtta "online açık" kalmış olsa da): sayfa randevu yerine telefonu gösterir.
        var bookable = p.GetProperty("treatments").EnumerateArray().ToDictionary(t => t.GetProperty("name").GetProperty("tr").GetString()!, t => t.GetProperty("canBookOnline").GetBoolean());
        Assert.True(bookable["Diş beyazlatma"]);
        Assert.False(bookable["Acil muayene (ağrı, şişlik, kanama)"]);
        Assert.Equal(40.98, p.GetProperty("latitude").GetDouble());
        Assert.Equal(7, p.GetProperty("openingHours").GetArrayLength());
        Assert.Equal("Monday", p.GetProperty("openingHours")[0].GetProperty("dayOfWeek").GetString());
        // Büyük harfle yazılan slug da çalışır.
        Assert.Equal(HttpStatusCode.OK, (await _api.Anon().GetAsync($"/api/v1/public/clinics/{c.Slug.ToUpperInvariant()}")).StatusCode);
    }

    [Fact]
    public async Task Hidden_sections_and_map_setting_are_respected()
    {
        var c = await Setup(showMap: false);
        var order = new[] { "Dentists", "About", "Treatments", "Gallery", "Faq", "OpeningHours", "Contact" };
        await c.Admin.PutJson("/api/v1/clinic/page/sections", new { sections = order.Select(k => new { key = k, isVisible = k is not ("Gallery" or "Faq") }) });
        var p = await (await _api.Anon().GetAsync($"/api/v1/public/clinics/{c.Slug}")).ReadAs<JsonElement>();
        Assert.Equal(["Dentists", "About", "Treatments", "OpeningHours", "Contact"], p.GetProperty("sections").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(JsonValueKind.Null, p.GetProperty("latitude").ValueKind);
        Assert.Equal(JsonValueKind.Null, p.GetProperty("longitude").ValueKind);
    }

    [Fact]
    public async Task Draft_is_hidden_from_visitors_but_admin_can_preview()
    {
        var c = await Setup(publish: false);
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Anon().GetAsync($"/api/v1/public/clinics/{c.Slug}")).StatusCode);
        var preview = await (await c.Admin.GetAsync("/api/v1/clinic/page/preview")).ReadAs<JsonElement>();
        Assert.True(preview.GetProperty("isPreview").GetBoolean());
        Assert.Equal("Hakkımızda metni", preview.GetProperty("about").GetProperty("tr").GetString());
        Assert.DoesNotContain("\"price", preview.GetRawText(), StringComparison.OrdinalIgnoreCase);

        foreach (var role in new[] { "Receptionist", "Dentist" })
        {
            var u = await _api.CreateStaff(c.Admin, role);
            var client = await _api.As(u.Email, u.Password);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/clinic/page/preview")).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.Anon().GetAsync("/api/v1/clinic/page/preview")).StatusCode);

        // Yayından kaldırılınca tekrar gizlenir.
        await c.Admin.PostJson("/api/v1/clinic/page/publish", new { publish = true });
        Assert.Equal(HttpStatusCode.OK, (await _api.Anon().GetAsync($"/api/v1/public/clinics/{c.Slug}")).StatusCode);
        await c.Admin.PostJson("/api/v1/clinic/page/publish", new { publish = false });
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Anon().GetAsync($"/api/v1/public/clinics/{c.Slug}")).StatusCode);
    }

    [Fact]
    public async Task Unknown_and_suspended_clinics_return_404_and_data_never_mixes_between_clinics()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Anon().GetAsync("/api/v1/public/clinics/olmayan-klinik")).StatusCode);
        var a = await Setup();
        var b = await Setup();
        await b.Admin.PostJson("/api/v1/clinic/dentists", new { fullName = "Dt. Sadece B", isBookableOnline = true, isVisibleOnPage = true, isActive = true });
        await b.Admin.PostJson("/api/v1/clinic/page/faqs", new { question = new { tr = "B sorusu?" }, answer = new { tr = "B." } });
        var pa = (await (await _api.Anon().GetAsync($"/api/v1/public/clinics/{a.Slug}")).Content.ReadAsStringAsync());
        Assert.DoesNotContain("Sadece B", pa);
        Assert.DoesNotContain("B sorusu", pa);

        var sa = await _api.AsSuperAdmin();
        Assert.Equal(HttpStatusCode.NoContent, (await sa.PostJson($"/api/v1/admin/clinics/{a.Id}/suspend", new { reason = "Test askıya alma" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Anon().GetAsync($"/api/v1/public/clinics/{a.Slug}")).StatusCode);
        var sitemap = await (await _api.Anon().GetAsync("/api/v1/public/sitemap.xml")).Content.ReadAsStringAsync();
        Assert.DoesNotContain($"/klinik/{a.Slug}<", sitemap);
        Assert.Contains($"/klinik/{b.Slug}</loc>", sitemap);
        Assert.Contains($"/klinik/{b.Slug}?lang=en</loc>", sitemap);
        Assert.Contains("hreflang=\"en\"", sitemap);
    }

    [Fact]
    public async Task Sitemap_lists_only_published_pages()
    {
        var draft = await Setup(publish: false);
        var res = await _api.Anon().GetAsync("/api/v1/public/sitemap.xml");
        Assert.Equal("application/xml", res.Content.Headers.ContentType?.MediaType);
        var xml = await res.Content.ReadAsStringAsync();
        Assert.StartsWith("<?xml", xml);
        Assert.DoesNotContain($"/klinik/{draft.Slug}", xml);
        System.Xml.Linq.XDocument.Parse(xml); // geçerli XML
    }
}
