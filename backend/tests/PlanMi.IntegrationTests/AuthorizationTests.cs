using System.Net;
using System.Text.Json;

namespace PlanMi.IntegrationTests;

/// <summary>Rol tabanlı yetkilendirme ve klinikler arası izolasyon.</summary>
[Collection(ApiCollection.Name)]
public class AuthorizationTests(PlanMiFactory f)
{
    private readonly TestApi _api = new(f);

    [Theory]
    [InlineData("/api/v1/admin/clinics")]
    [InlineData("/api/v1/clinic/staff")]
    [InlineData("/api/v1/auth/me")]
    public async Task Anonymous_gets_401(string url) =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.Anon().GetAsync(url)).StatusCode);

    [Fact]
    public async Task Clinic_admin_cannot_use_platform_admin_endpoints()
    {
        var (_, email, pw) = await _api.CreateClinicWithAdmin();
        var c = _api.Anon().WithToken((await _api.Login(email, pw)).AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/admin/clinics")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/admin/audit-logs")).StatusCode);
    }

    [Theory]
    [InlineData("Dentist")]
    [InlineData("Receptionist")]
    public async Task Non_admin_staff_cannot_manage_staff(string role)
    {
        var (_, email, pw) = await _api.CreateClinicWithAdmin();
        var admin = _api.Anon().WithToken((await _api.Login(email, pw)).AccessToken);
        var staff = await _api.CreateStaff(admin, role);
        var c = _api.Anon().WithToken((await _api.Login(staff.Email, staff.Password)).AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/clinic/staff")).StatusCode);
    }

    [Fact]
    public async Task Super_admin_platform_token_cannot_open_clinic_panel_without_view_session()
    {
        var sa = await _api.AsSuperAdmin();
        Assert.Equal(HttpStatusCode.Forbidden, (await sa.GetAsync("/api/v1/clinic/staff")).StatusCode);
    }

    [Fact]
    public async Task Clinic_cannot_see_or_modify_other_clinics_staff()
    {
        var a = await _api.CreateClinicWithAdmin();
        var b = await _api.CreateClinicWithAdmin();
        var adminA = _api.Anon().WithToken((await _api.Login(a.AdminEmail, a.Password)).AccessToken);
        var adminB = _api.Anon().WithToken((await _api.Login(b.AdminEmail, b.Password)).AccessToken);
        var staffB = await _api.CreateStaff(adminB, "Receptionist");

        var listA = await (await adminA.GetAsync("/api/v1/clinic/staff")).ReadAs<JsonElement>();
        Assert.DoesNotContain(listA.EnumerateArray(), u => u.GetProperty("email").GetString() == staffB.Email);

        var update = await adminA.PutJson($"/api/v1/clinic/staff/{staffB.Id}",
            new { fullName = "Ele geçirildi", role = "ClinicAdmin", isActive = true, preferredLanguage = "Tr" });
        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        var reset = await adminA.PostJson($"/api/v1/clinic/staff/{staffB.Id}/password-reset", new { });
        Assert.Equal(HttpStatusCode.NotFound, reset.StatusCode);
    }

    [Fact]
    public async Task Clinic_admin_cannot_create_super_admin()
    {
        var (_, email, pw) = await _api.CreateClinicWithAdmin();
        var admin = _api.Anon().WithToken((await _api.Login(email, pw)).AccessToken);
        var res = await admin.PostJson("/api/v1/clinic/staff", new { fullName = "X", email = TestApi.Unique("x") + "@t.test", role = "SuperAdmin" });
        Assert.Equal("user.invalidRole", await res.ErrorCode());
    }

    [Fact]
    public async Task Last_clinic_admin_cannot_be_demoted()
    {
        var (clinicId, email, pw) = await _api.CreateClinicWithAdmin();
        var sa = await _api.AsSuperAdmin();
        var users = await (await sa.GetAsync($"/api/v1/admin/users?clinicId={clinicId}")).ReadAs<JsonElement>();
        var adminId = users.GetProperty("items")[0].GetProperty("id").GetGuid();
        var res = await sa.PutJson($"/api/v1/admin/users/{adminId}/role", new { role = "Dentist" });
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Equal("user.lastClinicAdmin", await res.ErrorCode());
    }

    [Fact]
    public async Task Suspended_clinic_users_cannot_login_or_refresh()
    {
        var (clinicId, email, pw) = await _api.CreateClinicWithAdmin();
        var session = await _api.Login(email, pw);
        var sa = await _api.AsSuperAdmin();
        Assert.Equal(HttpStatusCode.NoContent,
            (await sa.PostJson($"/api/v1/admin/clinics/{clinicId}/suspend", new { reason = "Ödeme yapılmadı" })).StatusCode);

        var login = await _api.Anon().PostJson("/api/v1/auth/login", new { email, password = pw });
        Assert.Equal("auth.clinicSuspended", await login.ErrorCode());
        var refresh = await _api.Anon().PostJson("/api/v1/auth/refresh", new { refreshToken = session.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);

        await sa.PostJson($"/api/v1/admin/clinics/{clinicId}/activate", new { });
        await _api.Login(email, pw);
    }

    [Fact]
    public async Task Role_change_takes_effect_on_next_login_and_old_refresh_is_revoked()
    {
        var (clinicId, email, pw) = await _api.CreateClinicWithAdmin();
        var admin = _api.Anon().WithToken((await _api.Login(email, pw)).AccessToken);
        var staff = await _api.CreateStaff(admin, "Receptionist");
        var staffSession = await _api.Login(staff.Email, staff.Password);

        var sa = await _api.AsSuperAdmin();
        Assert.Equal(HttpStatusCode.NoContent, (await sa.PutJson($"/api/v1/admin/users/{staff.Id}/role", new { role = "ClinicAdmin" })).StatusCode);

        var refresh = await _api.Anon().PostJson("/api/v1/auth/refresh", new { refreshToken = staffSession.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        var promoted = _api.Anon().WithToken((await _api.Login(staff.Email, staff.Password)).AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await promoted.GetAsync("/api/v1/clinic/staff")).StatusCode);
    }
}
