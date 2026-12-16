using PlanMi.Application.Common;

namespace PlanMi.Infrastructure.Persistence;

/// <summary>
/// İlk süper admin hangi bilgilerle oluşturulur?
/// - Development: Seed__* verilmemişse bilinen geliştirme hesabı (admin@planmi.local) kullanılır.
/// - Diğer tüm ortamlar: Seed__SuperAdminEmail ve Seed__SuperAdminPassword ZORUNLU; geliştirme
///   varsayılanları (e-posta veya şifre) asla kabul edilmez, aksi halde uygulama başlamaz.
/// </summary>
public static class SuperAdminSeedPolicy
{
    public const string DevEmail = "admin@planmi.local";
    public const string DevPassword = "ChangeMe!12345";

    public sealed record SeedAccount(string Email, string Password, string Name);

    public static SeedAccount Resolve(bool isDevelopment, string? email, string? password, string? name)
    {
        var displayName = string.IsNullOrWhiteSpace(name) ? "PlanMi Admin" : name.Trim();

        if (isDevelopment)
            return new SeedAccount(
                string.IsNullOrWhiteSpace(email) ? DevEmail : email.Trim(),
                string.IsNullOrWhiteSpace(password) ? DevPassword : password,
                displayName);

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException(
                "Veritabanında süper admin yok. Bu ortamda Seed__SuperAdminEmail ve Seed__SuperAdminPassword ortam değişkenleri zorunludur.");
        if (!Security.IsValidEmail(email))
            throw new InvalidOperationException("Seed__SuperAdminEmail geçerli bir e-posta adresi değil.");
        if (email.Trim().Equals(DevEmail, StringComparison.OrdinalIgnoreCase) || password == DevPassword)
            throw new InvalidOperationException(
                "Geliştirme ortamının varsayılan süper admin bilgileri bu ortamda kullanılamaz. Seed__SuperAdmin* değerlerini değiştirin.");
        try
        {
            Security.EnsurePasswordPolicy(password);
        }
        catch (ValidationAppException)
        {
            throw new InvalidOperationException("Seed__SuperAdminPassword şifre politikasını karşılamıyor (en az 10 karakter, harf ve rakam).");
        }
        return new SeedAccount(email.Trim(), password, displayName);
    }
}
