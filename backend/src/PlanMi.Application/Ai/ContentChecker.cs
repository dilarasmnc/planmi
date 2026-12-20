using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PlanMi.Application.Ai;

/// <param name="Category">`ProhibitedPhrases` kategorisi (guarantee, superlative, price, painless, testimonial, beforeAfter).</param>
/// <param name="Text">Asıl metindeki ifade (gösterim için; ör. "Garantili").</param>
public sealed record ContentFinding(string Category, string Text);

/// <summary>
/// Metinde <see cref="ProhibitedPhrases"/> ifadelerini bulur. Yalnızca uyarı üretir; hiçbir kaydı engellemez.
/// Katlama karakter karakter yapılır (uzunluk korunur), böylece bulunan ifade asıl metinden gösterilir.
/// </summary>
public static class ContentChecker
{
    private static readonly (string Category, Regex Pattern)[] Rules = ProhibitedPhrases.Categories
        .Select(c => (c.Key, new Regex(
            $@"(?<![a-z0-9])(?:{string.Join('|', c.Phrases.Select(p => p.Replace(" ", "[^a-z0-9%]+")))})[a-z0-9]*",
            RegexOptions.CultureInvariant | RegexOptions.Compiled)))
        .ToArray();

    public static IReadOnlyList<ContentFinding> Find(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var folded = Fold(text);
        var found = new List<ContentFinding>();
        foreach (var (category, pattern) in Rules)
            foreach (Match m in pattern.Matches(folded))
            {
                var original = text.Substring(m.Index, m.Length).Trim();
                if (!found.Any(f => f.Category == category && string.Equals(f.Text, original, StringComparison.CurrentCultureIgnoreCase)))
                    found.Add(new ContentFinding(category, original));
            }
        return found;
    }

    /// <summary>Uzunluğu koruyan katlama: Türkçe küçük harf, aksansız ASCII, harf/rakam/% dışı → boşluk.</summary>
    public static string Fold(string text)
    {
        var tr = CultureInfo.GetCultureInfo("tr-TR");
        var sb = new StringBuilder(text.Length);
        foreach (var raw in text)
        {
            var ch = char.ToLower(raw, tr);
            ch = ch switch
            {
                'ı' => 'i', 'ş' => 's', 'ğ' => 'g', 'ç' => 'c', 'ö' => 'o', 'ü' => 'u',
                _ => ch.ToString().Normalize(NormalizationForm.FormD)[0],
            };
            sb.Append(char.IsLetterOrDigit(ch) || ch == '%' ? ch : ' ');
        }
        return sb.ToString();
    }
}
