using PlanMi.Application.Common;

namespace PlanMi.Infrastructure.Demo;

/// <summary>
/// <c>seed-demo</c> nerede ve hangi şifreyle çalışır (4.4)?
/// <list type="bullet">
/// <item>Development: her zaman; şifre <c>Demo__Password</c> verilmezse geliştirme şifresi <see cref="DemoContent.DevPassword"/>.</item>
/// <item>Diğer ortamlar: yalnızca <c>Demo__AllowSeed=true</c> ile ve <c>Demo__Password</c> zorunlu (repo public: repodaki geliştirme
/// şifresi reddedilir; şifre politikası: en az 10 karakter, harf + rakam). Aksi halde hiçbir şeye dokunulmaz.</item>
/// </list>
/// </summary>
public static class DemoSeedPolicy
{
    public static string ResolvePassword(bool isDevelopment, bool allowSeed, string? password)
    {
        if (!isDevelopment && !allowSeed)
            throw new InvalidOperationException("seed-demo bu ortamda kapalı. Yalnızca demo ortamında, geçici olarak Demo__AllowSeed=true ile çalıştırın.");
        if (string.IsNullOrWhiteSpace(password))
        {
            if (isDevelopment) return DemoContent.DevPassword;
            throw new InvalidOperationException("Demo__Password zorunlu: demo hesaplarının şifresi ortam değişkeninden gelir.");
        }
        if (!isDevelopment && password == DemoContent.DevPassword)
            throw new InvalidOperationException("Demo__Password repodaki geliştirme şifresi olamaz.");
        try
        {
            Security.EnsurePasswordPolicy(password);
        }
        catch (ValidationAppException)
        {
            throw new InvalidOperationException("Demo__Password şifre politikasını karşılamıyor (en az 10 karakter, harf ve rakam).");
        }
        return password;
    }
}
