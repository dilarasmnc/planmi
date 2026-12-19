using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PlanMi.Application.Ai;

/// <summary>
/// Şikâyet metninde acil belirti arar — AI'dan BAĞIMSIZ, sunucuda, anahtar kelimeyle (TR/EN). Hasta AI onayı vermese de,
/// AI servisi hata verse de çalışır; AI'ın ayrıca işaretlemesi yalnızca ek güvencedir. Tutucudur: yanlış alarm (ör. "ateşim
/// yok") kabul edilir, çünkü sonucu yalnızca "kliniği hemen arayın" uyarısı + telefondur; randevu yine alınabilir.
/// Karşılaştırma Türkçe küçük harf + aksan katlamasıyla yapılır ("ŞİŞLİK", "sislik", "şişti" eşleşir).
/// </summary>
public static class EmergencyDetector
{
    /// <summary>Kategori → katlanmış metinde aranan kalıplar (kelime başı sınırlı; Türkçe ekler için sonu açık).</summary>
    private static readonly (string Category, Regex Pattern)[] Rules =
    [
        ("swelling", P(@"sis(lik|ti|mis|iyor|me|kin)", @"swell", @"swollen")),
        ("bleeding", P(@"kanama", @"kaniyor", @"kanadi", @"kaniyo", @"kan (geliyor|akiyor|duru?mu?yor)", @"bleed", @"blood")),
        ("fever", P(@"ates", @"fever", @"high temperature")),
        ("trauma", P(@"travma", @"darbe", @"kaza(?!n)", @"dustum", @"carpti", @"carpma", @"yumruk", @"trauma", @"injur",
            @"accident", @"knocked", @"\bhit\b", @"i fell")),
        ("broken", P(@"kirildi", @"kirik", @"kirdim", @"catladi", @"koptu", @"yerinden cikti", @"disim dustu", @"broke", @"broken",
            @"cracked", @"knocked out", @"tooth fell out")),
        ("severePain", P(@"dayanilmaz", @"katlanilmaz", @"siddetli", @"cok fazla agri", @"agridan uyuyam", @"unbearable",
            @"excruciating", @"severe pain", @"severe toothache", @"can ?not sleep", @"cant sleep")),
        ("airway", P(@"nefes alam", @"nefes darlig", @"yutkunam", @"yutam", @"agzimi acam", @"cenem kilit",
            @"(difficulty|trouble|hard) breathing", @"cant breathe", @"can ?not breathe", @"short(ness)? of breath", @"(difficulty|trouble|cant|can ?not) swallow", @"cant open my mouth", @"can ?not open my mouth")),
        ("abscess", P(@"apse", @"abscess", @"irin", @"\bpus\b")),
    ];

    private static Regex P(params string[] alternatives) =>
        new($@"(?<![a-z0-9])(?:{string.Join('|', alternatives)})", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool IsEmergency(string? text) => Categories(text).Count > 0;

    /// <summary>Eşleşen kategoriler (test ve log için; metnin kendisi loglanmaz).</summary>
    public static IReadOnlyList<string> Categories(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var folded = Fold(text);
        return Rules.Where(r => r.Pattern.IsMatch(folded)).Select(r => r.Category).ToList();
    }

    /// <summary>Türkçe küçük harf, aksanları ASCII'ye katla, kesme işaretini kaldır, harf/rakam dışını boşluğa çevir.</summary>
    public static string Fold(string text)
    {
        var lower = text.ToLower(CultureInfo.GetCultureInfo("tr-TR"));
        var sb = new StringBuilder(lower.Length);
        foreach (var ch in lower.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(ch switch
            {
                'ı' => 'i', 'ş' => 's', 'ğ' => 'g', 'ç' => 'c', 'ö' => 'o', 'ü' => 'u',
                '\'' or '’' or '`' => '\0',
                _ => char.IsLetterOrDigit(ch) ? ch : ' ',
            });
        }
        return Regex.Replace(sb.ToString().Replace("\0", ""), @"\s+", " ").Trim();
    }
}
