using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PlanMi.Application.Common;
using PlanMi.Infrastructure.Persistence;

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

    // ---- Oturum yenileme (F2.2): yanıtı ağda kaybolan istemciye 5 dakikalık, tek seferlik tolerans ----

    private Task<HttpResponseMessage> Refresh(string token) => _api.Anon().PostJson("/api/v1/auth/refresh", new { refreshToken = token });

    private async Task<LoginResult> RefreshOk(string token)
    {
        var res = await Refresh(token);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.ReadAs<LoginResult>();
    }

    private async Task RefreshRejected(string token)
    {
        var res = await Refresh(token);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        Assert.Equal("auth.invalidRefreshToken", await res.ErrorCode());
    }

    /// <summary>Değiştirilmiş token'ın yenilenme anını geçmişe alır (saat ileri alınmış gibi).</summary>
    private Task AgeRotation(string token, TimeSpan age) => WithDb(db =>
    {
        var hash = Security.Hash(token);
        return db.RefreshTokens.Where(t => t.TokenHash == hash).ExecuteUpdateAsync(u => u.SetProperty(t => t.RevokedAtUtc, DateTime.UtcNow - age));
    });

    private Task<int> OpenSessions(string email) => WithDb(db => db.RefreshTokens.CountAsync(t => t.User!.Email == email && t.RevokedAtUtc == null));

    private async Task<T> WithDb<T>(Func<AppDbContext, Task<T>> query)
    {
        using var scope = f.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<List<JsonElement>> Audit(Guid clinicId, string action)
    {
        var sa = await _api.AsSuperAdmin();
        var logs = await (await sa.GetAsync($"/api/v1/admin/audit-logs?clinicId={clinicId}&action={action}")).ReadAs<JsonElement>();
        return logs.GetProperty("items").EnumerateArray().ToList();
    }

    private static int ClosedSessions(JsonElement log) =>
        JsonDocument.Parse(log.GetProperty("details").GetString()!).RootElement.GetProperty("closedSessions").GetInt32();

    [Fact]
    public async Task Refresh_token_rotates_and_lost_response_can_be_retried_once()
    {
        var (clinicId, email, password) = await _api.CreateClinicWithAdmin();
        var first = await _api.Login(email, password);
        var lost = await RefreshOk(first.RefreshToken);
        Assert.NotEqual(first.RefreshToken, lost.RefreshToken);

        // Yanıt istemciye ulaşmadı: eski token bir kez daha kabul edilir, kaybolan token kapanır.
        var retried = await RefreshOk(first.RefreshToken);
        Assert.NotEqual(lost.RefreshToken, retried.RefreshToken);
        Assert.Equal(1, await OpenSessions(email));
        Assert.Equal(email, Assert.Single(await Audit(clinicId, "auth.refreshRetry")).GetProperty("actorEmail").GetString());
        Assert.Empty(await Audit(clinicId, "auth.refreshReuse"));

        await RefreshOk(retried.RefreshToken); // oturum normal sürer
    }

    [Fact]
    public async Task Second_retry_closes_all_sessions_and_is_audited()
    {
        var (clinicId, email, password) = await _api.CreateClinicWithAdmin();
        var other = await _api.Login(email, password); // ikinci cihaz
        var first = await _api.Login(email, password);
        await RefreshOk(first.RefreshToken);
        var retried = await RefreshOk(first.RefreshToken);

        await RefreshRejected(first.RefreshToken);

        Assert.Equal(0, await OpenSessions(email));
        var log = Assert.Single(await Audit(clinicId, "auth.refreshReuse"));
        Assert.Equal(email, log.GetProperty("actorEmail").GetString());
        Assert.Equal(2, ClosedSessions(log));
        await RefreshRejected(retried.RefreshToken);
        await RefreshRejected(other.RefreshToken);
        Assert.Single(await Audit(clinicId, "auth.refreshReuse")); // kapatılacak oturum kalmadıysa yeni kayıt yazılmaz
    }

    [Fact]
    public async Task Token_closed_by_a_retry_gets_no_tolerance()
    {
        var (_, email, password) = await _api.CreateClinicWithAdmin();
        var first = await _api.Login(email, password);
        var lost = await RefreshOk(first.RefreshToken);
        await RefreshOk(first.RefreshToken);

        await RefreshRejected(lost.RefreshToken);
        Assert.Equal(0, await OpenSessions(email));
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(6, false)]
    public async Task Retry_is_accepted_only_within_five_minutes(int minutes, bool accepted)
    {
        var (_, email, password) = await _api.CreateClinicWithAdmin();
        var first = await _api.Login(email, password);
        await RefreshOk(first.RefreshToken);
        await AgeRotation(first.RefreshToken, TimeSpan.FromMinutes(minutes));

        if (accepted) await RefreshOk(first.RefreshToken);
        else await RefreshRejected(first.RefreshToken);
        Assert.Equal(accepted ? 1 : 0, await OpenSessions(email));
    }

    [Fact]
    public async Task Retry_is_rejected_when_the_replacement_was_already_used()
    {
        var (clinicId, email, password) = await _api.CreateClinicWithAdmin();
        var first = await _api.Login(email, password);
        var second = await RefreshOk(first.RefreshToken);
        var third = await RefreshOk(second.RefreshToken);

        await RefreshRejected(first.RefreshToken);
        await RefreshRejected(third.RefreshToken);
        Assert.Equal(0, await OpenSessions(email));
        Assert.Single(await Audit(clinicId, "auth.refreshReuse"));
    }

    [Theory]
    [InlineData("logout")]
    [InlineData("logoutWithOldToken")]
    [InlineData("logoutAll")]
    [InlineData("changePassword")]
    [InlineData("adminRevokesSessions")]
    [InlineData("adminDeactivates")]
    public async Task Retry_is_rejected_after_the_session_was_closed(string how)
    {
        var (_, adminEmail, adminPassword) = await _api.CreateClinicWithAdmin();
        var admin = await _api.As(adminEmail, adminPassword);
        var (id, email, password) = await _api.CreateStaff(admin, "Receptionist");
        var first = await _api.Login(email, password);
        var second = await RefreshOk(first.RefreshToken);
        var me = _api.Anon().WithToken(second.AccessToken);

        var res = how switch
        {
            "logout" => await _api.Anon().PostJson("/api/v1/auth/logout", new { refreshToken = second.RefreshToken }),
            "logoutWithOldToken" => await _api.Anon().PostJson("/api/v1/auth/logout", new { refreshToken = first.RefreshToken }),
            "logoutAll" => await me.PostJson("/api/v1/auth/logout-all", new { }),
            "changePassword" => await me.PostJson("/api/v1/auth/change-password", new { currentPassword = password, newPassword = "Baska-Sifre-2026" }),
            "adminRevokesSessions" => await admin.PostJson($"/api/v1/clinic/staff/{id}/revoke-sessions", new { }),
            _ => await admin.PutJson($"/api/v1/clinic/staff/{id}", new { fullName = "Personel", role = "Receptionist", isActive = false, preferredLanguage = "Tr" }),
        };
        Assert.True(res.IsSuccessStatusCode, $"{how}: {res.StatusCode}");
        Assert.Equal(0, await OpenSessions(email));

        await RefreshRejected(first.RefreshToken);
        Assert.Equal(0, await OpenSessions(email));
    }

    [Fact]
    public async Task Concurrent_refreshes_leave_exactly_one_open_session()
    {
        for (var round = 0; round < 5; round++)
        {
            var (clinicId, email, password) = await _api.CreateClinicWithAdmin();
            var first = await _api.Login(email, password);

            // Sıraya girerler: biri yeniler, diğeri tek seferlik toleransı kullanır.
            var both = await Task.WhenAll(Refresh(first.RefreshToken), Refresh(first.RefreshToken));
            Assert.All(both, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
            Assert.Equal(1, await OpenSessions(email));
            Assert.Single(await Audit(clinicId, "auth.refreshRetry"));

            // Üçüncü deneme çalınma sayılır.
            await RefreshRejected(first.RefreshToken);
            Assert.Equal(0, await OpenSessions(email));
        }
    }

    [Fact]
    public async Task Concurrent_retries_use_the_tolerance_only_once()
    {
        var (clinicId, email, password) = await _api.CreateClinicWithAdmin();
        var first = await _api.Login(email, password);
        await RefreshOk(first.RefreshToken);

        var both = await Task.WhenAll(Refresh(first.RefreshToken), Refresh(first.RefreshToken));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Unauthorized], both.Select(r => r.StatusCode).Order());
        Assert.Equal(0, await OpenSessions(email));
        Assert.Single(await Audit(clinicId, "auth.refreshRetry"));
        Assert.Single(await Audit(clinicId, "auth.refreshReuse"));
    }

    [Fact]
    public async Task Logout_all_closes_every_device_and_is_audited()
    {
        var (clinicId, email, password) = await _api.CreateClinicWithAdmin();
        var phone = await _api.Login(email, password);
        var web = await _api.Login(email, password);

        var res = await _api.Anon().WithToken(web.AccessToken).PostJson("/api/v1/auth/logout-all", new { });
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        await RefreshRejected(phone.RefreshToken);
        await RefreshRejected(web.RefreshToken);
        Assert.Equal(2, ClosedSessions(Assert.Single(await Audit(clinicId, "auth.logoutAll"))));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.Anon().PostJson("/api/v1/auth/logout-all", new { })).StatusCode);
        await _api.Login(email, password); // şifre değişmez
    }

    [Fact]
    public async Task Admin_closes_only_own_staff_sessions()
    {
        var (clinicId, adminEmail, adminPassword) = await _api.CreateClinicWithAdmin();
        var admin = await _api.As(adminEmail, adminPassword);
        var (id, email, password) = await _api.CreateStaff(admin, "Dentist");
        var session = await _api.Login(email, password);
        var url = $"/api/v1/clinic/staff/{id}/revoke-sessions";

        // Personelin kendisi ve başka kliniğin yöneticisi yapamaz.
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.Anon().WithToken(session.AccessToken).PostJson(url, new { })).StatusCode);
        var (_, otherEmail, otherPassword) = await _api.CreateClinicWithAdmin();
        var foreign = await (await _api.As(otherEmail, otherPassword)).PostJson(url, new { });
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(1, await OpenSessions(email));

        var res = await admin.PostJson(url, new { });
        Assert.Equal(1, (await res.ReadAs<JsonElement>()).GetProperty("closedSessions").GetInt32());
        await RefreshRejected(session.RefreshToken);
        Assert.Equal(1, await OpenSessions(adminEmail));
        var log = Assert.Single(await Audit(clinicId, "clinic.staff.revokeSessions"));
        Assert.Equal(adminEmail, log.GetProperty("actorEmail").GetString());
        Assert.Equal(id.ToString(), log.GetProperty("entityId").GetString());
        Assert.Equal(1, ClosedSessions(log));
        await _api.Login(email, password);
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
