using Microsoft.Extensions.Configuration;

namespace PlanMi.Infrastructure;

/// <summary>
/// Canlı ortam ayar denetimi (4.4). Development ve Testing dışındaki her ortamda web sunucusu başlamadan önce çalışır; sorun varsa
/// veritabanına dokunmadan, hangi değişkenin yanlış olduğunu yazarak durur. Kurallar:
/// <list type="bullet">
/// <item><c>Cors__AllowedOrigins</c> boş olamaz; her öğe yalnızca köken (yol yok), <c>https</c>, localhost/joker değil.</item>
/// <item><c>App__PublicWebUrl</c> <c>https</c>, localhost değil ve kökeni CORS listesinde (e-posta bağlantıları gerçek siteye gitsin).</item>
/// <item><c>Jwt__SigningKey</c> örnek değer (<c>CHANGE_ME…</c>) olamaz.</item>
/// <item><c>Jobs__AllowManualKvkkRun</c> sunucuda <c>false</c> olmalı (panelden gerçek KVKK çalıştırması yalnızca geliştirmede;
/// başka sağlayıcıda cron bayrağı yalnızca kendi <c>kvkk-job</c> komutuna verir, bu denetim CLI komutlarında çalışmaz).</item>
/// </list>
/// Web arayüzünün CSP'si derleme anında yalnızca <c>VITE_API_BASE_URL</c>, karo sunucusu ve <c>VITE_CSP_IMG_SOURCES</c> kökenlerinden
/// oluşur; deploy iş akışı bunların https ve localhost olmadığını ayrıca denetler.
/// </summary>
public static class ProductionSettings
{
    public static bool Applies(string environmentName) =>
        !environmentName.Equals("Development", StringComparison.OrdinalIgnoreCase) &&
        !environmentName.Equals("Testing", StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<string> Problems(IConfiguration c)
    {
        var problems = new List<string>();
        var origins = (c["Cors:AllowedOrigins"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (origins.Length == 0) problems.Add("Cors__AllowedOrigins boş: web arayüzünün https adresini yazın (ör. https://xxx.azurestaticapps.net).");
        foreach (var o in origins)
        {
            if (o.Contains('*')) problems.Add($"Cors__AllowedOrigins joker içeremez: {o}");
            else if (!IsPublicHttps(o, out var u)) problems.Add($"Cors__AllowedOrigins yalnızca https ve localhost olmayan adres içerir: {o}");
            else if (u!.AbsolutePath != "/" || o.TrimEnd('/') != u.GetLeftPart(UriPartial.Authority))
                problems.Add($"Cors__AllowedOrigins öğesi yalnızca köken olmalı (yol veya sondaki / yok): {o}");
        }
        var web = c["App:PublicWebUrl"];
        if (!IsPublicHttps(web, out var webUri))
            problems.Add("App__PublicWebUrl https olmalı ve localhost olmamalı (e-posta bağlantıları bu adrese gider).");
        else if (!origins.Contains(webUri!.GetLeftPart(UriPartial.Authority), StringComparer.OrdinalIgnoreCase))
            problems.Add("App__PublicWebUrl kökeni Cors__AllowedOrigins listesinde değil.");
        if ((c["Jwt:SigningKey"] ?? "").Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
            problems.Add("Jwt__SigningKey örnek değerde: rastgele, en az 32 karakterlik bir değer girin.");
        if (c.GetValue("Jobs:AllowManualKvkkRun", false))
            problems.Add("Jobs__AllowManualKvkkRun canlı ortamda false olmalı (KVKK işi Azure Functions'ta 03:00'te çalışır).");
        return problems;
    }

    private static bool IsPublicHttps(string? value, out Uri? uri)
    {
        uri = null;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return false;
        if (u.IsLoopback || u.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
            return false;
        uri = u;
        return true;
    }
}
