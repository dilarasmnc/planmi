using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PlanMi.Api.Infrastructure;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Auth;
using PlanMi.Application.Common;

namespace PlanMi.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(AuthService auth, ITenantContext tenant) : ControllerBase
{
    [HttpPost("login"), EnableRateLimiting(RateLimitPolicies.Auth)]
    public Task<AuthResult> Login(LoginRequest req, CancellationToken ct) => auth.LoginAsync(req, ct);

    [HttpPost("refresh"), EnableRateLimiting(RateLimitPolicies.Refresh)]
    public Task<AuthResult> Refresh(RefreshRequest req, CancellationToken ct) => auth.RefreshAsync(req, ct);

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(RefreshRequest req, CancellationToken ct)
    {
        await auth.LogoutAsync(req, ct);
        return NoContent();
    }

    /// <summary>Kullanıcı var olsun olmasın her zaman 202 döner.</summary>
    [HttpPost("forgot-password"), EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest req, CancellationToken ct)
    {
        await auth.ForgotPasswordAsync(req, ct);
        return Accepted();
    }

    [HttpPost("reset-password"), EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest req, CancellationToken ct)
    {
        await auth.ResetPasswordAsync(req, ct);
        return NoContent();
    }

    [Authorize, HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest req, CancellationToken ct)
    {
        if (tenant.IsSuperAdminViewSession) throw new ForbiddenAppException("admin.viewSessionScope");
        await auth.ChangePasswordAsync(tenant.UserId!.Value, req, ct);
        return NoContent();
    }

    /// <summary>Kullanıcının tüm cihazlardaki oturumlarını kapatır (cihaz kaybı).</summary>
    [Authorize, HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll(CancellationToken ct)
    {
        if (tenant.IsSuperAdminViewSession) throw new ForbiddenAppException("admin.viewSessionScope");
        await auth.LogoutAllAsync(tenant.UserId!.Value, ct);
        return NoContent();
    }

    [Authorize, HttpGet("me")]
    public async Task<object> Me(CancellationToken ct)
    {
        var me = await auth.GetMeAsync(tenant.UserId!.Value, ct);
        return new
        {
            user = me,
            activeClinicId = tenant.ClinicId,
            viewSession = tenant.IsSuperAdminViewSession ? new { editMode = tenant.IsEditMode } : null,
        };
    }
}
