using System.Net;
using System.Text.Json;

namespace PlanMi.IntegrationTests;

/// <summary>Süper adminin klinik paneline erişimi: salt okunur varsayılan, gerekçeli düzenleme, her erişim audit'te.</summary>
[Collection(ApiCollection.Name)]
public class ViewSessionTests(PlanMiFactory f)
{
    private readonly TestApi _api = new(f);

    private async Task<(HttpClient Client, Guid ClinicId)> StartViewSession(bool edit, string? reason = null)
    {
        var (clinicId, _, _) = await _api.CreateClinicWithAdmin();
        var sa = await _api.AsSuperAdmin();
        var res = await sa.PostJson($"/api/v1/admin/clinics/{clinicId}/view-session", new { editMode = edit, reason });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var token = (await res.ReadAs<JsonElement>()).GetProperty("accessToken").GetString()!;
        return (_api.Anon().WithToken(token), clinicId);
    }

    [Fact]
    public async Task Read_only_session_can_read_but_not_write()
    {
        var (c, _) = await StartViewSession(edit: false);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/v1/clinic/staff")).StatusCode);

        var write = await c.PostJson("/api/v1/clinic/staff", new { fullName = "X", email = TestApi.Unique("x") + "@t.test", role = "Dentist" });
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
        Assert.Equal("admin.readOnlySession", await write.ErrorCode());
    }

    [Fact]
    public async Task View_session_token_cannot_reach_platform_admin_endpoints()
    {
        var (c, _) = await StartViewSession(edit: true, reason: "Destek talebi #123 inceleniyor");
        var res = await c.GetAsync("/api/v1/admin/clinics");
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        Assert.Equal("admin.viewSessionScope", await res.ErrorCode());
    }

    [Fact]
    public async Task Edit_mode_requires_reason()
    {
        var (clinicId, _, _) = await _api.CreateClinicWithAdmin();
        var sa = await _api.AsSuperAdmin();
        var res = await sa.PostJson($"/api/v1/admin/clinics/{clinicId}/view-session", new { editMode = true, reason = "" });
        Assert.Equal("admin.editReasonRequired", await res.ErrorCode());
    }

    [Fact]
    public async Task Edit_session_can_write_and_every_request_is_audited()
    {
        var (c, clinicId) = await StartViewSession(edit: true, reason: "Klinik talebiyle personel ekleme");
        await c.GetAsync("/api/v1/clinic/staff");
        var write = await c.PostJson("/api/v1/clinic/staff", new { fullName = "Destek Ekledi", email = TestApi.Unique("d") + "@t.test", role = "Dentist" });
        Assert.Equal(HttpStatusCode.OK, write.StatusCode);

        var sa = await _api.AsSuperAdmin();
        var logs = await (await sa.GetAsync($"/api/v1/admin/audit-logs?clinicId={clinicId}&pageSize=100")).ReadAs<JsonElement>();
        var actions = logs.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("action").GetString()).ToList();
        Assert.Contains("admin.viewSession.startEdit", actions);
        Assert.Contains("admin.viewSession.read", actions);
        Assert.Contains("admin.viewSession.write", actions);
        Assert.Contains("clinic.staff.create", actions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cannot_close_all_sessions_of_the_super_admin(bool edit)
    {
        var (c, _) = await StartViewSession(edit, edit ? "Destek talebi 4512" : null);
        var res = await c.PostJson("/api/v1/auth/logout-all", new { });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task Super_admin_actions_are_audited()
    {
        var (clinicId, _, _) = await _api.CreateClinicWithAdmin();
        var sa = await _api.AsSuperAdmin();
        await sa.PostJson($"/api/v1/admin/clinics/{clinicId}/suspend", new { reason = "Test askıya alma" });
        var logs = await (await sa.GetAsync($"/api/v1/admin/audit-logs?clinicId={clinicId}")).ReadAs<JsonElement>();
        var items = logs.GetProperty("items").EnumerateArray().ToList();
        var suspend = items.Single(i => i.GetProperty("action").GetString() == "admin.clinic.suspend");
        Assert.Equal(PlanMiFactory.SuperAdminEmail, suspend.GetProperty("actorEmail").GetString());
        Assert.Contains(items, i => i.GetProperty("action").GetString() == "admin.clinic.create");
    }
}
