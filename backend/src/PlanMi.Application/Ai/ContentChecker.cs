using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PlanMi.Application.Ai;

/// <param name="Category">`ProhibitedPhrases` kategorisi (guarantee, superlative, price, painless, testimonial, beforeAfter) veya
/// <see cref="ContentChecker.TitleCategory"/>.</param>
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

    public const string TitleCategory = "title";

    /// <summary>
    /// Unvan uyuşmazlığı: hekimin kayıtlı unvanında "Dr." yokken metinde adının önünde Dr./Doctor/Doktor geçiyorsa bulur
    /// ("Dt. Elif Kaya" → "Dr. Elif Kaya", "Dr. Kaya"). Yalnızca ad veya soyad yazılmışsa ve aynı adı taşıyan "Dr." unvanlı başka
    /// bir hekim varsa uyarı verilmez (kimin kastedildiği belli değil).
    /// </summary>
    public static IReadOnlyList<ContentFinding> FindTitleMismatches(string? text, IEnumerable<(string? Title, string FullName)> dentists)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var people = dentists.Select(d => (IsDr: DoctorTitle.IsMatch(Fold(d.Title ?? "")),
            Name: Fold(d.FullName).Split(' ', StringSplitOptions.RemoveEmptyEntries))).Where(d => d.Name.Length > 0).ToList();
        var doctorNames = people.Where(p => p.IsDr).SelectMany(p => new[] { string.Join(' ', p.Name), p.Name[0], p.Name[^1] }).ToHashSet();
        var folded = Fold(text);
        var found = new List<ContentFinding>();
        foreach (var p in people.Where(p => !p.IsDr))
        {
            var names = new[] { string.Join(' ', p.Name), p.Name[0], p.Name[^1] }.Distinct().Where(n => !doctorNames.Contains(n))
                .Select(n => Regex.Escape(n).Replace(@"\ ", "[^a-z0-9]+")).ToList();
            if (names.Count == 0) continue;
            var pattern = $@"(?<![a-z0-9])(?:dr|doctor|doktor)[^a-z0-9]+(?:(?:dt|dis hekimi)[^a-z0-9]+)?(?:{string.Join('|', names)})(?![a-z0-9])";
            foreach (Match m in Regex.Matches(folded, pattern, RegexOptions.CultureInvariant))
            {
                var original = text.Substring(m.Index, m.Length).Trim();
                if (!found.Any(f => string.Equals(f.Text, original, StringComparison.CurrentCultureIgnoreCase)))
                    found.Add(new ContentFinding(TitleCategory, original));
            }
        }
        return found;
    }

    private static readonly Regex DoctorTitle = new(@"(?<![a-z0-9])(?:dr|doktor|doctor)(?![a-z0-9])", RegexOptions.CultureInvariant);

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
