namespace PlanMi.Api.Infrastructure;

/// <summary>
/// Lokal geliştirme kolaylığı: çalışma dizininden yukarı doğru ilk .env dosyasını bulup ortam
/// değişkeni olarak yükler. Zaten tanımlı değişkenlerin üzerine yazmaz (canlıda platform ayarları geçerli).
/// </summary>
public static class DotEnv
{
    public static void LoadIfPresent()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, ".env"))) dir = dir.Parent;
        if (dir is null) return;

        foreach (var raw in File.ReadAllLines(Path.Combine(dir.FullName, ".env")))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var idx = line.IndexOf('=');
            if (idx <= 0) continue;
            var key = line[..idx].Trim();
            var value = line[(idx + 1)..].Trim().Trim('"');
            if (Environment.GetEnvironmentVariable(key) is null) Environment.SetEnvironmentVariable(key, value);
        }
    }
}
