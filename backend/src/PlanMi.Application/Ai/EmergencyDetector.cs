using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PlanMi.Application.Ai;

/// <summary>
/// Şikâyet metninde acil belirti arar — AI'dan BAĞIMSIZ, sunucuda, anahtar kelimeyle (TR/EN). Hasta AI onayı vermese de,
/// AI servisi hata verse de çalışır; AI'ın ayrıca işaretlemesi yalnızca ek güvencedir. Kelime listesi ve kurallar
/// <see cref="EmergencyKeywords"/>'te (tek yer); burada yalnızca uygulama mantığı var:
/// cümlelere bölme → katlama → olumsuzluk ("ateşim yok", "no fever") → niteleyici/bağlam (kanama).
/// </summary>
public static class EmergencyDetector
{
    private const RegexOptions Opt = RegexOptions.CultureInvariant | RegexOptions.Compiled;

    private sealed record CompiledRule(EmergencyRule Rule, Regex Term, Regex? Requires, Regex? NotIn, Regex? EvenIn);

    private static readonly CompiledRule[] Rules = EmergencyKeywords.Rules
        .Select(r => new CompiledRule(r,
            // Kelime başından eşleşir; eşleşme kelime sonuna kadar uzatılır ki olumsuzluk hemen ardından aranabilsin.
            new Regex($@"(?<![a-z0-9])(?:{string.Join('|', r.Terms)})[a-z0-9]*", Opt),
            AnyOf(r.Requires), AnyOf(r.NotIn), AnyOf(r.EvenIn)))
        .ToArray();

    private static Regex? AnyOf(string[]? alternatives) =>
        alternatives is { Length: > 0 } ? new Regex($@"(?<![a-z0-9])(?:{string.Join('|', alternatives)})", Opt) : null;

    private static readonly string NegAfter = string.Join('|', EmergencyKeywords.NegationAfter);
    private static readonly string NegBefore = string.Join('|', EmergencyKeywords.NegationBefore);

    /// <summary>TR: "ateşim yok", "ateşim de yok", "kırık değil".</summary>
    private static readonly Regex NegatedAfter = new($@"^ (?:(?:de|da|hic|ise|falan|filan) )*(?:{NegAfter})(?![a-z0-9])", Opt);

    /// <summary>TR: "şişlik ya da ateş yok" — yalnızca araya giren kelime de bir belirtiyse ("şişti ve ağrı yok" olumsuz değil).</summary>
    private static readonly Regex NegatedAfterList = new(
        $@"^ (?:ya da|yada|veya|ve|ne de|ile) (?<other>[a-z0-9]+)(?: (?:de|da))* (?:{NegAfter})(?![a-z0-9])", Opt);

    /// <summary>EN: "no fever", "not swollen", "don't have a fever".</summary>
    private static readonly Regex NegatedBefore = new($@"(?<![a-z0-9])(?:{NegBefore})(?: (?:a|an|any))? $", Opt);

    /// <summary>EN: "no fever or swelling" — ikinci belirti için; araya giren kelime de bir belirti olmalı.</summary>
    private static readonly Regex NegatedBeforeList = new(
        $@"(?<![a-z0-9])(?:{NegBefore})(?: (?:a|an|any))? (?<other>[a-z0-9]+) (?:or|nor|and) $", Opt);

    /// <summary>Tek kelimenin herhangi bir kuralın belirtisi olup olmadığı (liste olumsuzlukları için).</summary>
    private static bool IsSymptomWord(string word) => Rules.Any(r => r.Term.Match(word) is { Success: true, Index: 0 } m && m.Length == word.Length);

    /// <summary>Cümle sınırları (niteleyici ve bağlam aynı cümlede aranır).</summary>
    private static readonly Regex SentenceBreak = new(@"[.!?;\r\n]+", Opt);

    public static bool IsEmergency(string? text) => Categories(text).Count > 0;

    /// <summary>Eşleşen kategoriler (test ve log için; metnin kendisi loglanmaz).</summary>
    public static IReadOnlyList<string> Categories(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var sentences = SentenceBreak.Split(text).Select(Fold).Where(s => s.Length > 0).ToList();
        return Rules
            .Where(r => sentences.Any(s => Matches(r, s)))
            .Select(r => r.Rule.Category)
            .ToList();
    }

    private static bool Matches(CompiledRule r, string sentence)
    {
        var present = r.Term.Matches(sentence).Any(m => !IsNegated(sentence, m));
        if (!present) return false;
        if (r.NotIn is not null && r.NotIn.IsMatch(sentence))
            return r.EvenIn is not null && r.EvenIn.IsMatch(sentence);
        return r.Requires is null || r.Requires.IsMatch(sentence);
    }

    private static bool IsNegated(string sentence, Match m)
    {
        var after = sentence[(m.Index + m.Length)..];
        var before = sentence[..m.Index];
        if (NegatedAfter.IsMatch(after) || NegatedBefore.IsMatch(before)) return true;
        var list = NegatedAfterList.Match(after);
        if (list.Success && IsSymptomWord(list.Groups["other"].Value)) return true;
        list = NegatedBeforeList.Match(before);
        return list.Success && IsSymptomWord(list.Groups["other"].Value);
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
