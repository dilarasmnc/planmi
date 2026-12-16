using System.Net;
using System.Text.Json;

namespace PlanMi.IntegrationTests;

[Collection(ApiCollection.Name)]
public class AuthTests(PlanMiFactory f)
{
    private readonly TestApi _api = new(f);

    [Fact]
    public async Task SuperAdmin_seed_can_login_and_me_returns_role()
    {
        var sa = await _api.AsSuperAdmin();
        var me = await (await sa.GetAsync("/api/v1/auth/me")).ReadAs<JsonElement>();
        Assert.Equal("SuperAdmin", me.GetProperty("user").GetProperty("role").GetString());
    }

    [Fact]
    public async Task Wrong_password_returns_401_with_error_code()
    {
        var res = await _api.Anon().PostJson("/api/v1/auth/login", new { email = PlanMiFactory.SuperAdminEmail, password = "yanlis-sifre-1" });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        Assert.Equal("auth.invalidCredentials", await res.ErrorCode());
    }

    [Fact]
    public async Task Unknown_email_gives_same_error_as_wrong_password()
    {
        var res = await _api.Anon().PostJson("/api/v1/auth/login", new { email = "yok@planmi.test", password = "Herhangi-123" });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        Assert.Equal("auth.invalidCredentials", await res.ErrorCode());
    }

    [Fact]
    public async Task Account_locks_after_5_failures()
    {
        var (_, email, password) = await _api.CreateClinicWithAdmin();
        for (var i = 0; i < 5; i++)
            await _api.Anon().PostJson("/api/v1/auth/login", new { email, password = "yanlis-sifre-" + i });

        var res = await _api.Anon().PostJson("/api/v1/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        Assert.Equal("auth.lockedOut", await res.ErrorCode());
    }

    [Fact]
    public async Task Refresh_token_rotates_and_reuse_revokes_all_sessions()
    {
        var (_, email, password) = await _api.CreateClinicWithAdmin();
        var first = await _api.Login(email, password);

        var r1 = await _api.Anon().PostJson("/api/v1/auth/refresh", new { refreshToken = first.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
        var second = await r1.ReadAs<LoginResult>();
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);

        // Eski token tekrar kullanılırsa (çalınma şüphesi) reddedilir ve yeni token da iptal edilir.
        var reuse = await _api.Anon().PostJson("/api/v1/auth/refresh", new { refreshToken = first.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        var afterReuse = await _api.Anon().PostJson("/api/v1/auth/refresh", new { refreshToken = second.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, afterReuse.StatusCode);
    }

    [Fact]
    public async Task Forgot_password_does_not_reveal_unknown_emails_and_reset_token_is_single_use()
    {
        var unknown = await _api.Anon().PostJson("/api/v1/auth/forgot-password", new { email = "kimse@planmi.test" });
        Assert.Equal(HttpStatusCode.Accepted, unknown.StatusCode);
        Assert.Null(f.Emails.LastTokenFor("kimse@planmi.test"));

        var (_, email, _) = await _api.CreateClinicWithAdmin();
        var known = await _api.Anon().PostJson("/api/v1/auth/forgot-password", new { email });
        Assert.Equal(HttpStatusCode.Accepted, known.StatusCode);
        var token = f.Emails.LastTokenFor(email)!;

        var ok = await _api.Anon().PostJson("/api/v1/auth/reset-password", new { token, newPassword = "Baska-Sifre-2026" });
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
        var again = await _api.Anon().PostJson("/api/v1/auth/reset-password", new { token, newPassword = "Ucuncu-Sifre-2026" });
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Equal("auth.invalidResetToken", await again.ErrorCode());

        await _api.Login(email, "Baska-Sifre-2026");
    }

    [Fact]
    public async Task Weak_password_is_rejected_on_reset()
    {
        var (_, email, _) = await _api.CreateClinicWithAdmin();
        await _api.Anon().PostJson("/api/v1/auth/forgot-password", new { email });
        var res = await _api.Anon().PostJson("/api/v1/auth/reset-password", new { token = f.Emails.LastTokenFor(email), newPassword = "kisa" });
        Assert.Equal("auth.weakPassword", await res.ErrorCode());
    }

    [Fact]
    public async Task Login_is_audited_with_the_signed_in_user_as_actor()
    {
        var (clinicId, email, password) = await _api.CreateClinicWithAdmin();
        await _api.Login(email, password);
        var sa = await _api.AsSuperAdmin();
        var logs = await (await sa.GetAsync($"/api/v1/admin/audit-logs?clinicId={clinicId}&action=auth.login")).ReadAs<JsonElement>();
        var item = logs.GetProperty("items").EnumerateArray().First();
        Assert.Equal(email, item.GetProperty("actorEmail").GetString());
        Assert.Equal("ClinicAdmin", item.GetProperty("actorRole").GetString());
    }
}
