using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace PlanMi.Application.Common;

public static partial class Security
{
    /// <summary>URL-güvenli, kriptografik rastgele token. DB'de yalnızca hash'i saklanır.</summary>
    public static string NewToken(int bytes = 32) =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public static string NormalizeEmail(string email) => email.Trim().ToUpperInvariant();

    public static bool IsValidEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email) && email.Length <= 256 && EmailRegex().IsMatch(email.Trim());

    /// <summary>En az 10 karakter, en az bir harf ve bir rakam.</summary>
    public static void EnsurePasswordPolicy(string? password)
    {
        if (password is null || password.Length < 10 || password.Length > 128
            || !password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            throw new ValidationAppException("auth.weakPassword", "Password does not meet policy");
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailRegex();
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public sealed class AppOptions
{
    /// <summary>Frontend'in public adresi; e-posta linkleri buna göre oluşturulur.</summary>
    public string PublicWebUrl { get; set; } = "http://localhost:5173";
}
