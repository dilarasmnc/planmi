using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Auth;

public sealed record AccessToken(string Token, DateTime ExpiresAtUtc);

/// <summary>Süper adminin bir klinik paneline girişi için token içeriği.</summary>
public sealed record ViewSessionClaims(Guid ClinicId, bool EditMode, string? Reason);

/// <summary>JWT üretimi. API katmanında implemente edilir (Application JWT kütüphanesine bağlı değil).</summary>
public interface ITokenService
{
    AccessToken CreateAccessToken(User user, ViewSessionClaims? viewSession = null);
    TimeSpan RefreshTokenLifetime { get; }
}

public sealed record UserDto(Guid Id, string Email, string FullName, UserRole Role, Guid? ClinicId, string? ClinicName, Language PreferredLanguage);

public sealed record AuthResult(string AccessToken, DateTime AccessTokenExpiresAtUtc, string RefreshToken, DateTime RefreshTokenExpiresAtUtc, UserDto User);

public sealed record LoginRequest(string Email, string Password);
public sealed record RefreshRequest(string RefreshToken);
public sealed record ForgotPasswordRequest(string Email);
public sealed record ResetPasswordRequest(string Token, string NewPassword);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
