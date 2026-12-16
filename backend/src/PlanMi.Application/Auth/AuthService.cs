using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Auth;

public sealed class AuthService(
    IAppDbContext db,
    IPasswordHasher<User> hasher,
    ITokenService tokens,
    IClock clock,
    PasswordResetService resets,
    IAuditLogger audit)
{
    public const int MaxFailedLogins = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public async Task<AuthResult> LoginAsync(LoginRequest req, CancellationToken ct)
    {
        var invalid = new UnauthorizedAppException("auth.invalidCredentials", "Invalid credentials");
        if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrEmpty(req.Password)) throw invalid;

        var norm = Security.NormalizeEmail(req.Email);
        var user = await db.Users.Include(u => u.Clinic).FirstOrDefaultAsync(u => u.NormalizedEmail == norm, ct);
        if (user is null)
        {
            // Zamanlama farkıyla kullanıcı varlığı sızmasın diye yine de hash doğrulaması yapılır.
            hasher.VerifyHashedPassword(new User(), DummyHash, req.Password);
            throw invalid;
        }

        var now = clock.UtcNow;
        if (user.LockoutEndUtc > now) throw new UnauthorizedAppException("auth.lockedOut", "Account temporarily locked");

        var result = hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password);
        if (result == PasswordVerificationResult.Failed)
        {
            user.FailedLoginCount++;
            if (user.FailedLoginCount >= MaxFailedLogins)
            {
                user.LockoutEndUtc = now.Add(LockoutDuration);
                user.FailedLoginCount = 0;
            }
            await db.SaveChangesAsync(ct);
            throw invalid;
        }

        EnsureCanSignIn(user);

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
            user.PasswordHash = hasher.HashPassword(user, req.Password);
        user.FailedLoginCount = 0;
        user.LockoutEndUtc = null;
        user.LastLoginAtUtc = now;

        var auth = IssueTokens(user);
        audit.Add("auth.login", nameof(User), user.Id.ToString(), clinicId: user.ClinicId);
        await db.SaveChangesAsync(ct);
        return auth;
    }

    public async Task<AuthResult> RefreshAsync(RefreshRequest req, CancellationToken ct)
    {
        var invalid = new UnauthorizedAppException("auth.invalidRefreshToken", "Invalid refresh token");
        if (string.IsNullOrWhiteSpace(req.RefreshToken)) throw invalid;

        var hash = Security.Hash(req.RefreshToken);
        var token = await db.RefreshTokens.Include(t => t.User!).ThenInclude(u => u.Clinic)
            .FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token?.User is null) throw invalid;

        var now = clock.UtcNow;
        if (token.RevokedAtUtc is not null)
        {
            // Daha önce kullanılmış (döndürülmüş) token tekrar geldi: çalınmış olabilir → tüm oturumları kapat.
            await RevokeAllAsync(token.UserId, ct);
            throw invalid;
        }
        if (token.ExpiresAtUtc <= now) throw invalid;

        EnsureCanSignIn(token.User);

        var auth = IssueTokens(token.User, out var newToken);
        token.RevokedAtUtc = now;
        token.ReplacedByTokenId = newToken.Id;
        await db.SaveChangesAsync(ct);
        return auth;
    }

    public async Task LogoutAsync(RefreshRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.RefreshToken)) return;
        var hash = Security.Hash(req.RefreshToken);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash && t.RevokedAtUtc == null, ct);
        if (token is null) return;
        token.RevokedAtUtc = clock.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Kullanıcı var olsa da olmasa da aynı yanıt döner (e-posta numaralandırmasını önler).</summary>
    public async Task ForgotPasswordAsync(ForgotPasswordRequest req, CancellationToken ct)
    {
        if (!Security.IsValidEmail(req.Email)) return;
        var norm = Security.NormalizeEmail(req.Email);
        var user = await db.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == norm && u.IsActive, ct);
        if (user is null) return;
        await resets.IssueAsync(user, isInvitation: false, initiatedBy: null, ct);
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest req, CancellationToken ct)
    {
        var invalid = new ValidationAppException("auth.invalidResetToken", "Invalid or expired token");
        if (string.IsNullOrWhiteSpace(req.Token)) throw invalid;
        Security.EnsurePasswordPolicy(req.NewPassword);

        var hash = Security.Hash(req.Token);
        var now = clock.UtcNow;
        var token = await db.PasswordResetTokens.Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token?.User is null || token.UsedAtUtc is not null || token.ExpiresAtUtc <= now || !token.User.IsActive)
            throw invalid;

        var user = token.User;
        user.PasswordHash = hasher.HashPassword(user, req.NewPassword);
        user.SecurityStamp++;
        user.FailedLoginCount = 0;
        user.LockoutEndUtc = null;
        token.UsedAtUtc = now;
        await RevokeAllAsync(user.Id, ct, save: false);
        audit.Add("auth.passwordReset", nameof(User), user.Id.ToString(), clinicId: user.ClinicId);
        await db.SaveChangesAsync(ct);
    }

    public async Task ChangePasswordAsync(Guid userId, ChangePasswordRequest req, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct) ?? throw new UnauthorizedAppException();
        if (hasher.VerifyHashedPassword(user, user.PasswordHash, req.CurrentPassword ?? "") == PasswordVerificationResult.Failed)
            throw new ValidationAppException("auth.wrongCurrentPassword", "Current password is wrong");
        Security.EnsurePasswordPolicy(req.NewPassword);
        user.PasswordHash = hasher.HashPassword(user, req.NewPassword);
        user.SecurityStamp++;
        await RevokeAllAsync(user.Id, ct, save: false);
        audit.Add("auth.passwordChanged", nameof(User), user.Id.ToString(), clinicId: user.ClinicId);
        await db.SaveChangesAsync(ct);
    }

    public async Task<UserDto> GetMeAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.Include(u => u.Clinic).FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new UnauthorizedAppException();
        return ToDto(user);
    }

    public static UserDto ToDto(User u) =>
        new(u.Id, u.Email, u.FullName, u.Role, u.ClinicId, u.Clinic?.Name, u.PreferredLanguage);

    private static void EnsureCanSignIn(User user)
    {
        if (!user.IsActive) throw new UnauthorizedAppException("auth.userInactive", "User is inactive");
        if (user.Role != UserRole.SuperAdmin)
        {
            if (user.Clinic is null) throw new UnauthorizedAppException("auth.invalidCredentials", "User has no clinic");
            if (user.Clinic.Status == ClinicStatus.Suspended)
                throw new UnauthorizedAppException("auth.clinicSuspended", "Clinic is suspended");
        }
    }

    private AuthResult IssueTokens(User user) => IssueTokens(user, out _);

    private AuthResult IssueTokens(User user, out RefreshToken refresh)
    {
        var access = tokens.CreateAccessToken(user);
        var raw = Security.NewToken(48);
        refresh = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = Security.Hash(raw),
            ExpiresAtUtc = clock.UtcNow.Add(tokens.RefreshTokenLifetime),
        };
        db.RefreshTokens.Add(refresh);
        return new AuthResult(access.Token, access.ExpiresAtUtc, raw, refresh.ExpiresAtUtc, ToDto(user));
    }

    private async Task RevokeAllAsync(Guid userId, CancellationToken ct, bool save = true)
    {
        var now = clock.UtcNow;
        var active = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAtUtc == null).ToListAsync(ct);
        foreach (var t in active) t.RevokedAtUtc = now;
        if (save) await db.SaveChangesAsync(ct);
    }

    // Gerçek bir hash (rastgele parola) — yalnızca var olmayan kullanıcıda sabit süre için.
    private static readonly string DummyHash = new PasswordHasher<User>().HashPassword(new User(), Security.NewToken());
}
