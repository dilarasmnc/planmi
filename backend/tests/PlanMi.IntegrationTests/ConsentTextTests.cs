using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace PlanMi.IntegrationTests;

/// <summary>KVKK metinleri: şablondan ilk sürüm, sürümleme (değiştirilemez geçmiş), yetki, alan doldurma, herkese açık okuma, izolasyon.</summary>
[Collection(ApiCollection.Name)]
public class ConsentTextTests(PlanMiFactory f)
{
    private readonly TestApi _api = new(f);

    private sealed record Clinic(Guid Id, HttpClient Admin, string Email, string Password, string Slug);

    private async Task<Clinic> Setup(bool publishPage = false)
    {
        var (id, email, pw) = await _api.CreateClinicWithAdmin();
        var admin = await _api.As(email, pw);
        var s = await (await admin.GetAsync("/api/v1/clinic/settings")).ReadAs<JsonElement>();
        Assert.Equal(HttpStatusCode.OK, (await admin.PutJson("/api/v1/clinic/settings", new
        {
            name = s.GetProperty("name").GetString(), defaultLanguage = "Tr", phone = "0216 000 00 00", email = "kvkk@gulus.example",
            address = "Moda Cd. 1", city = "İstanbul", district = "Kadıköy", slotStepMinutes = 15, onlineBookingAutoConfirm = true,
            patientChangeDeadlineHours = 24, reminder2hEnabled = true, patientDataRetentionMonths = 96, complaintRetentionDays = 180,
        })).StatusCode);
        if (publishPage)
        {
            await admin.PutJson("/api/v1/clinic/page", new { about = new { tr = "Hakkımızda" }, showMap = false });
            Assert.Equal(HttpStatusCode.OK, (await admin.PostJson("/api/v1/clinic/page/publish", new { publish = true })).StatusCode);
        }
        return new Clinic(id, admin, email, pw, s.GetProperty("slug").GetString()!);
    }

    private static async Task<JsonElement> Overview(HttpClient c) =>
        await (await c.GetAsync("/api/v1/clinic/consent-texts")).ReadAs<JsonElement>();

    private static JsonElement Current(JsonElement overview, string kind) =>
        overview.GetProperty("current").EnumerateArray().Single(t => t.GetProperty("kind").GetString() == kind);

    private static Task<HttpResponseMessage> Publish(HttpClient c, string kind, string tr, string? en, int basedOn) =>
        c.PostJson("/api/v1/clinic/consent-texts", new { kind, body = new { tr, en }, basedOnVersion = basedOn });

    [Fact]
    public async Task New_clinic_starts_with_template_v1_and_fields_are_filled_from_current_settings()
    {
        var c = await Setup();
        var o = await Overview(c.Admin);
        foreach (var kind in new[] { "InformationNotice", "ExplicitConsent" })
        {
            var t = Current(o, kind);
            Assert.Equal(1, t.GetProperty("version").GetInt32());
            Assert.True(t.GetProperty("isTemplate").GetBoolean());
            Assert.True(t.GetProperty("isCurrent").GetBoolean());
            Assert.Contains("{klinik_adi}", t.GetProperty("body").GetProperty("tr").GetString());
            Assert.DoesNotContain("{", t.GetProperty("rendered").GetProperty("tr").GetString());
            Assert.DoesNotContain("{", t.GetProperty("rendered").GetProperty("en").GetString());
        }
        var notice = Current(o, "InformationNotice").GetProperty("rendered").GetProperty("tr").GetString()!;
        Assert.Contains("kvkk@gulus.example", notice);
        Assert.Contains("Moda Cd. 1, Kadıköy / İstanbul", notice);
        Assert.Contains("son randevunuzdan itibaren 96 ay", notice);
        Assert.Contains("180 gün sonra", notice);
        Assert.Equal(2, o.GetProperty("history").GetArrayLength());
        Assert.Contains("klinik_eposta", o.GetProperty("fields").EnumerateArray().Select(x => x.GetString()));

        // İletişim bilgisi değişince yeni sürüm gerekmez: alanlar gösterimde güncel bilgiyle dolar.
        var s = await (await c.Admin.GetAsync("/api/v1/clinic/settings")).ReadAs<JsonElement>();
        var dict = JsonSerializer.Deserialize<Dictionary<string, object?>>(s.GetRawText())!;
        dict["email"] = "yeni@gulus.example";
        Assert.Equal(HttpStatusCode.OK, (await c.Admin.PutJson("/api/v1/clinic/settings", dict)).StatusCode);
        var after = Current(await Overview(c.Admin), "InformationNotice");
        Assert.Equal(1, after.GetProperty("version").GetInt32());
        Assert.Contains("yeni@gulus.example", after.GetProperty("rendered").GetProperty("tr").GetString());
    }

    [Fact]
    public async Task Publishing_creates_a_new_immutable_version_and_is_audited()
    {
        var c = await Setup();
        var v1 = Current(await Overview(c.Admin), "InformationNotice");
        var res = await Publish(c.Admin, "InformationNotice", "## Başlık\r\nKlinik: {klinik_adi}\r\n", "Clinic: {klinik_adi}", 1);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var v2 = await res.ReadAs<JsonElement>();
        Assert.Equal(2, v2.GetProperty("version").GetInt32());
        Assert.False(v2.GetProperty("isTemplate").GetBoolean());
        Assert.Equal("## Başlık\nKlinik: {klinik_adi}", v2.GetProperty("body").GetProperty("tr").GetString());
        var adminName = (await _api.Login(c.Email, c.Password)).User.GetProperty("fullName").GetString();
        Assert.Equal(adminName, v2.GetProperty("publishedBy").GetString());

        var o = await Overview(c.Admin);
        Assert.Equal(v2.GetProperty("id").GetGuid(), Current(o, "InformationNotice").GetProperty("id").GetGuid());
        Assert.Equal(1, Current(o, "ExplicitConsent").GetProperty("version").GetInt32()); // diğer tür etkilenmez
        Assert.Equal(3, o.GetProperty("history").GetArrayLength());

        // Eski sürüm değişmeden okunabilir (hastanın onayladığı metin).
        var old = await (await c.Admin.GetAsync($"/api/v1/clinic/consent-texts/{v1.GetProperty("id").GetGuid()}")).ReadAs<JsonElement>();
        Assert.Equal(1, old.GetProperty("version").GetInt32());
        Assert.False(old.GetProperty("isCurrent").GetBoolean());
        Assert.Equal(v1.GetProperty("body").GetProperty("tr").GetString(), old.GetProperty("body").GetProperty("tr").GetString());

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlanMi.Infrastructure.Persistence.AppDbContext>();
        Assert.True(await db.AuditLogs.IgnoreQueryFilters().AnyAsync(a => a.ClinicId == c.Id && a.Action == "consentText.publish"
            && a.EntityId == v2.GetProperty("id").GetGuid().ToString()));

        // Şablona geri dönmek de yeni sürümdür ve "şablon" olarak işaretlenir.
        var tpl = await (await c.Admin.GetAsync("/api/v1/clinic/consent-texts/template/InformationNotice")).ReadAs<JsonElement>();
        var back = await (await Publish(c.Admin, "InformationNotice", tpl.GetProperty("body").GetProperty("tr").GetString()!,
            tpl.GetProperty("body").GetProperty("en").GetString(), 2)).ReadAs<JsonElement>();
        Assert.Equal(3, back.GetProperty("version").GetInt32());
        Assert.True(back.GetProperty("isTemplate").GetBoolean());
    }

    [Fact]
    public async Task Publish_validation_unchanged_unknown_field_required_tr_and_stale_version()
    {
        var c = await Setup();
        var v1 = Current(await Overview(c.Admin), "ExplicitConsent").GetProperty("body");

        var res = await Publish(c.Admin, "ExplicitConsent", v1.GetProperty("tr").GetString()!, v1.GetProperty("en").GetString(), 1);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal("consentText.unchanged", await res.ErrorCode());

        res = await Publish(c.Admin, "ExplicitConsent", "Klinik: {klinik_adı} {klinik_adi}", null, 1);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal("consentText.unknownField", await res.ErrorCode());

        res = await Publish(c.Admin, "ExplicitConsent", "  ", "Only English", 1);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);

        res = await Publish(c.Admin, "ExplicitConsent", new string('a', 20001), null, 1);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await Publish(c.Admin, "ExplicitConsent", "Sürüm 2", null, 1)).StatusCode);
        // Başka bir yönetici sürüm 1 üzerinden düzenlemeye devam ederse sürüm 2'yi ezemez.
        res = await Publish(c.Admin, "ExplicitConsent", "Sürüm 1'den eski düzenleme", null, 1);
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Equal("consentText.stale", await res.ErrorCode());
        Assert.Equal(2, Current(await Overview(c.Admin), "ExplicitConsent").GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task Staff_can_read_only_admin_publishes_and_clinics_are_isolated()
    {
        var a = await Setup();
        var b = await Setup();
        var (_, recEmail, recPw) = await _api.CreateStaff(a.Admin, "Receptionist");
        var (_, denEmail, denPw) = await _api.CreateStaff(a.Admin, "Dentist");
        foreach (var (email, pw) in new[] { (recEmail, recPw), (denEmail, denPw) })
        {
            var staff = await _api.As(email, pw);
            Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync("/api/v1/clinic/consent-texts")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Publish(staff, "InformationNotice", "Personel metni", null, 1)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.Anon().GetAsync("/api/v1/clinic/consent-texts")).StatusCode);

        // B kliniği A'nın sürümünü kimliğiyle okuyamaz; kendi yayını A'yı etkilemez.
        var aNotice = Current(await Overview(a.Admin), "InformationNotice").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await b.Admin.GetAsync($"/api/v1/clinic/consent-texts/{aNotice}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Publish(b.Admin, "InformationNotice", "B metni", null, 1)).StatusCode);
        Assert.Equal(1, Current(await Overview(a.Admin), "InformationNotice").GetProperty("version").GetInt32());
        Assert.Equal(2, Current(await Overview(b.Admin), "InformationNotice").GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task Public_texts_only_for_published_page_and_show_current_rendered_version()
    {
        var draft = await Setup();
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Anon().GetAsync($"/api/v1/public/clinics/{draft.Slug}/consent-texts")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Anon().GetAsync("/api/v1/public/clinics/yok-boyle-klinik/consent-texts")).StatusCode);

        var c = await Setup(publishPage: true);
        var res = await _api.Anon().GetAsync($"/api/v1/public/clinics/{c.Slug.ToUpperInvariant()}/consent-texts");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("no-cache", res.Headers.CacheControl?.ToString());
        var dto = await res.ReadAs<JsonElement>();
        var texts = dto.GetProperty("texts").EnumerateArray().ToList();
        Assert.Equal(["InformationNotice", "ExplicitConsent"], texts.Select(t => t.GetProperty("kind").GetString()));
        Assert.All(texts, t => Assert.DoesNotContain("{", t.GetProperty("body").GetProperty("tr").GetString()));
        Assert.Contains("kvkk@gulus.example", texts[0].GetProperty("body").GetProperty("tr").GetString());
        var raw = dto.GetRawText();
        Assert.DoesNotContain("publishedBy", raw, StringComparison.OrdinalIgnoreCase);   // personel adı herkese açık değil
        Assert.DoesNotContain("templateVersion", raw, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(HttpStatusCode.OK, (await Publish(c.Admin, "InformationNotice", "Yeni metin: {klinik_telefonu}", "New: {klinik_telefonu}", 1)).StatusCode);
        var now = await (await _api.Anon().GetAsync($"/api/v1/public/clinics/{c.Slug}/consent-texts")).ReadAs<JsonElement>();
        var notice = now.GetProperty("texts")[0];
        Assert.Equal(2, notice.GetProperty("version").GetInt32());
        Assert.Equal("Yeni metin: 0216 000 00 00", notice.GetProperty("body").GetProperty("tr").GetString());
        Assert.Equal("New: 0216 000 00 00", notice.GetProperty("body").GetProperty("en").GetString());

        // Askıya alınan klinik: 404.
        var sa = await _api.AsSuperAdmin();
        Assert.Equal(HttpStatusCode.NoContent, (await sa.PostJson($"/api/v1/admin/clinics/{c.Id}/suspend", new { reason = "Test askıya alma" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Anon().GetAsync($"/api/v1/public/clinics/{c.Slug}/consent-texts")).StatusCode);
    }
    [Fact]
    public async Task Template_upgrade_shows_notice_to_admin_until_dismissed_and_is_audited()
    {
        var c = await Setup();
        var receptionist = await _api.CreateStaff(c.Admin, "Receptionist");
        var staff = await _api.As(receptionist.Email, receptionist.Password);
        Assert.Equal(HttpStatusCode.NoContent, (await c.Admin.GetAsync("/api/v1/clinic/consent-texts/upgrade-notice")).StatusCode);

        // Kliniğin metni eski bir şablon sürümündeymiş gibi: başlangıçtaki yükseltme yeni sürüm yayınlar ve uyarı açar.
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlanMi.Infrastructure.Persistence.AppDbContext>();
            foreach (var t in await db.ConsentTexts.IgnoreQueryFilters().Where(x => x.ClinicId == c.Id).ToListAsync()) t.TemplateVersion = "2000.1";
            db.DisableTenantGuard();
            await db.SaveChangesAsync();
            await PlanMi.Infrastructure.Persistence.DbInitializer.UpgradeConsentTemplatesAsync(db,
                Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance, default);
        }
        var overview = await Overview(c.Admin);
        Assert.Equal(2, Current(overview, "InformationNotice").GetProperty("version").GetInt32());
        Assert.Equal(2, Current(overview, "ExplicitConsent").GetProperty("version").GetInt32());
        var notice = await (await c.Admin.GetAsync("/api/v1/clinic/consent-texts/upgrade-notice")).ReadAs<JsonElement>();
        Assert.Equal(overview.GetProperty("templateVersion").GetString(), notice.GetProperty("templateVersion").GetString());

        // Yalnızca yöneticiye görünür ve yalnızca yönetici kapatır.
        Assert.Equal(HttpStatusCode.NoContent, (await staff.GetAsync("/api/v1/clinic/consent-texts/upgrade-notice")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostJson("/api/v1/clinic/consent-texts/upgrade-notice/dismiss", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.Admin.GetAsync("/api/v1/clinic/consent-texts/upgrade-notice")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await c.Admin.PostJson("/api/v1/clinic/consent-texts/upgrade-notice/dismiss", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.Admin.GetAsync("/api/v1/clinic/consent-texts/upgrade-notice")).StatusCode);

        using var s2 = f.Services.CreateScope();
        var db2 = s2.ServiceProvider.GetRequiredService<PlanMi.Infrastructure.Persistence.AppDbContext>();
        var actions = await db2.AuditLogs.Where(a => a.ClinicId == c.Id).Select(a => a.Action).ToListAsync();
        Assert.Equal(2, actions.Count(a => a == "consentText.templateUpgrade"));
        Assert.Contains("consentText.templateUpgradeNoticeDismissed", actions);
    }
}
