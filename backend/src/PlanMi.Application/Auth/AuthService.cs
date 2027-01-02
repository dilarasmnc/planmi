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
        audit.AddFor(user, "auth.login");
        await db.SaveChangesAsync(ct);
        return auth;
    }

    /// <summary>Yenileme yanıtı ağda kaybolan istemci eski token'ı bu süre içinde bir kez daha kullanabilir (F2.2).</summary>
    public static readonly TimeSpan RefreshRetryWindow = TimeSpan.FromMinutes(5);

    public async Task<AuthResult> RefreshAsync(RefreshRequest req, CancellationToken ct)
    {
        var auth = await OwnerOfAsync(req.RefreshToken, ct) is { } o
            ? await db.InSessionTransactionAsync(o.UserId, tc => RotateAsync(o.Hash, tc), ct)
            : null;
        return auth ?? throw new UnauthorizedAppException("auth.invalidRefreshToken", "Invalid refresh token");
    }

    /// <summary>Geçersiz token'da null döner (hata fırlatmak, yazılan iptalleri ve audit kaydını geri alırdı).</summary>
    private async Task<AuthResult?> RotateAsync(string hash, CancellationToken ct)
    {
        var token = await db.RefreshTokens.Include(t => t.User!).ThenInclude(u => u.Clinic).FirstAsync(t => t.TokenHash == hash, ct);
        var user = token.User!;
        var now = clock.UtcNow;
        RefreshToken? unused = null;
        if (token.RevokedAtUtc is not null)
        {
            unused = await UnusedReplacementAsync(token, now, ct);
            if (unused is null)
            {
                // Kullanılmış veya kapatılmış token tekrar geldi: çalınmış olabilir → tüm oturumları kapat.
                var closed = await RevokeAllAsync(user.Id, ct);
                if (closed > 0) audit.AddFor(user, "auth.refreshReuse", new { closedSessions = closed });
                await db.SaveChangesAsync(ct);
                return null;
            }
        }
        if (token.ExpiresAtUtc <= now) return null;

        EnsureCanSignIn(user);

        var auth = IssueTokens(user, out var newToken);
        if (unused is null)
        {
            token.RevokedAtUtc = now;
            token.ReplacedByTokenId = newToken.Id;
        }
        else
        {
            // Tek sefer: eski token kapatılan token'ı göstermeye devam eder, bir sonraki denemesi çalınma sayılır. Kapatılan token'ın
            // yerine verilen kaydedilmez; o da bu haktan yararlanamaz.
            unused.RevokedAtUtc = now;
            audit.AddFor(user, "auth.refreshRetry");
        }
        await db.SaveChangesAsync(ct);
        return auth;
    }

    /// <summary>
    /// Tolerans yalnızca son 5 dakikada yenilenmiş ve yerine verilen token hâlâ açık (hiç kullanılmamış) ise geçerlidir. Çıkış, şifre
    /// değişikliği ve yönetici işlemi açık token'ı kapattığı için tolerans kendiliğinden kalkar.
    /// </summary>
    private async Task<RefreshToken?> UnusedReplacementAsync(RefreshToken token, DateTime now, CancellationToken ct) =>
        token.ReplacedByTokenId is { } id && now - token.RevokedAtUtc <= RefreshRetryWindow
            ? await db.RefreshTokens.FirstOrDefaultAsync(t => t.Id == id && t.RevokedAtUtc == null, ct)
            : null;

    private async Task<(Guid UserId, string Hash)?> OwnerOfAsync(string? rawToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rawToken)) return null;
        var hash = Security.Hash(rawToken);
        var owner = await db.RefreshTokens.Where(t => t.TokenHash == hash).Select(t => (Guid?)t.UserId).FirstOrDefaultAsync(ct);
        return owner is { } id ? (id, hash) : null;
    }

    public async Task LogoutAsync(RefreshRequest req, CancellationToken ct)
    {
        if (await OwnerOfAsync(req.RefreshToken, ct) is not { } o) return;
        await db.InSessionTransactionAsync(o.UserId, async tc =>
        {
            var token = await db.RefreshTokens.FirstAsync(t => t.TokenHash == o.Hash, tc);
            // Yenileme yanıtı kaybolmuşsa istemci eski token'la çıkar: yerine verilen ve kimsenin almadığı token açık kalmamalı.
            var open = token.RevokedAtUtc is null ? token
                : await db.RefreshTokens.FirstOrDefaultAsync(t => t.Id == token.ReplacedByTokenId && t.RevokedAtUtc == null, tc);
            if (open is null) return false;
            open.RevokedAtUtc = clock.UtcNow;
            await db.SaveChangesAsync(tc);
            return true;
        }, ct);
    }

    /// <summary>"Tüm cihazlardan çıkış": isteği yapan oturum dahil kullanıcının tüm oturumları kapanır (erişim token'ı en fazla 15 dk yaşar).</summary>
    public Task LogoutAllAsync(Guid userId, CancellationToken ct) => db.InSessionTransactionAsync(userId, async tc =>
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, tc) ?? throw new UnauthorizedAppException();
        var closed = await RevokeAllAsync(userId, tc);
        audit.AddFor(user, "auth.logoutAll", new { closedSessions = closed });
        await db.SaveChangesAsync(tc);
        return closed;
    }, ct);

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
        var userId = await db.PasswordResetTokens.Where(t => t.TokenHash == hash).Select(t => (Guid?)t.UserId).FirstOrDefaultAsync(ct) ?? throw invalid;
        await db.InSessionTransactionAsync(userId, async tc =>
        {
            var now = clock.UtcNow;
            var token = await db.PasswordResetTokens.Include(t => t.User).FirstAsync(t => t.TokenHash == hash, tc);
            if (token.User is null || token.UsedAtUtc is not null || token.ExpiresAtUtc <= now || !token.User.IsActive)
                throw invalid;

            var user = token.User;
            user.PasswordHash = hasher.HashPassword(user, req.NewPassword);
            user.SecurityStamp++;
            user.FailedLoginCount = 0;
            user.LockoutEndUtc = null;
            token.UsedAtUtc = now;
            await RevokeAllAsync(user.Id, tc);
            audit.AddFor(user, "auth.passwordReset");
            await db.SaveChangesAsync(tc);
            return true;
        }, ct);
    }

    public Task ChangePasswordAsync(Guid userId, ChangePasswordRequest req, CancellationToken ct) => db.InSessionTransactionAsync(userId, async tc =>
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, tc) ?? throw new UnauthorizedAppException();
        if (hasher.VerifyHashedPassword(user, user.PasswordHash, req.CurrentPassword ?? "") == PasswordVerificationResult.Failed)
            throw new ValidationAppException("auth.wrongCurrentPassword", "Current password is wrong");
        Security.EnsurePasswordPolicy(req.NewPassword);
        user.PasswordHash = hasher.HashPassword(user, req.NewPassword);
        user.SecurityStamp++;
        await RevokeAllAsync(user.Id, tc);
        audit.AddFor(user, "auth.passwordChanged");
        await db.SaveChangesAsync(tc);
        return true;
    }, ct);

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

    /// <summary>Açık oturumları kapatır ve sayısını döner; kaydetmek çağırana aittir.</summary>
    private async Task<int> RevokeAllAsync(Guid userId, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var active = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAtUtc == null).ToListAsync(ct);
        foreach (var t in active) t.RevokedAtUtc = now;
        return active.Count;
    }

    // Gerçek bir hash (rastgele parola) — yalnızca var olmayan kullanıcıda sabit süre için.
    private static readonly string DummyHash = new PasswordHasher<User>().HashPassword(new User(), Security.NewToken());
}
