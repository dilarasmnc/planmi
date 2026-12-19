using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PlanMi.Application.Ai;

/// <summary>
/// Şikâyet metni bir AI hizmetine gönderilmeden ÖNCE kişisel bilgileri temizler (yalnızca hastanın ayrı AI aktarım
/// onayı varsa gönderilir; onay yoksa metin hiçbir dış servise gitmez). Kural tabanlı ve tutucu: e-posta, bağlantı,
/// tarih (doğum tarihi olabilir), IBAN, 7+ haneli numara (telefon, T.C. kimlik no, kart no, hasta/dosya no) ve
/// hastanın kendi adının parçaları yer tutucuya çevrilir. "3 gündür", "38 derece", "2 dişim" gibi kısa sayılar korunur.
/// Kural tabanlı temizlik her olasılığı yakalayamaz; bu yüzden ad/telefon/e-posta alanları zaten hiç gönderilmez.
/// </summary>
public static partial class PersonalDataScrubber
{
    public const string Email = "[e-posta]", Url = "[bağlantı]", Date = "[tarih]", Iban = "[IBAN]", Number = "[numara]", Name = "[ad]";

    [GeneratedRegex(@"[\p{L}\p{N}._%+\-]+@[\p{L}\p{N}.\-]+\.[\p{L}]{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"(?i)\b(?:https?://|www\.)\S+", RegexOptions.CultureInvariant)]
    private static partial Regex UrlPattern();

    // 12.03.1985, 12/3/85, 1985-03-12
    [GeneratedRegex(@"\b(?:\d{1,2}[./-]\d{1,2}[./-]\d{2,4}|\d{4}-\d{1,2}-\d{1,2})\b", RegexOptions.CultureInvariant)]
    private static partial Regex DatePattern();

    // TR + 24 hane (boşluklu yazım dahil)
    [GeneratedRegex(@"(?i)\bTR\s?\d{2}(?:\s?\d{4}){5}\s?\d{2}\b", RegexOptions.CultureInvariant)]
    private static partial Regex IbanPattern();

    // Rakam ve ayraçlardan (boşluk, -, ., parantez) oluşan dizi; toplam 7+ hane ise numara sayılır. Başta + olabilir.
    [GeneratedRegex(@"\+?\(?\d[\d\s().\-]{5,}\d", RegexOptions.CultureInvariant)]
    private static partial Regex NumberRunPattern();

    /// <param name="text">Hastanın yazdığı şikâyet.</param>
    /// <param name="patientName">Hastanın adı soyadı: metinde geçen parçaları (2+ harf) da çıkarılır.</param>
    public static string Scrub(string? text, string? patientName = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var s = text.Normalize(NormalizationForm.FormC);
        s = EmailPattern().Replace(s, Email);
        s = UrlPattern().Replace(s, Url);
        s = IbanPattern().Replace(s, Iban);
        s = DatePattern().Replace(s, Date);
        s = NumberRunPattern().Replace(s, m => m.Value.Count(char.IsDigit) >= 7 ? Number : m.Value);
        s = ScrubName(s, patientName);
        return CollapseSpaces(s).Trim();
    }

    private static string ScrubName(string s, string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return s;
        var tr = CultureInfo.GetCultureInfo("tr-TR");
        foreach (var part in name.Split((char[])[' ', '\t', '-', '.'], StringSplitOptions.RemoveEmptyEntries).Where(p => p.Length >= 2).Distinct())
        {
            // Türkçe büyük/küçük harf duyarsız (İ/i, I/ı) ve kelime sınırlı; "Ali'nin" gibi eklerde de yakalar.
            var pattern = $@"(?<![\p{{L}}\p{{N}}]){AnyCase(part, tr)}(?![\p{{L}}\p{{N}}])";
            s = Regex.Replace(s, pattern, Name, RegexOptions.CultureInvariant);
        }
        return s;
    }

    /// <summary>Her harf için Türkçe ve değişmez kültürde büyük/küçük karşılıklarını içeren karakter sınıfı.</summary>
    private static string AnyCase(string word, CultureInfo tr)
    {
        var sb = new StringBuilder();
        foreach (var ch in word)
        {
            var variants = new HashSet<char> { ch, char.ToUpper(ch, tr), char.ToLower(ch, tr), char.ToUpperInvariant(ch), char.ToLowerInvariant(ch) };
            sb.Append(variants.Count == 1 ? Regex.Escape(ch.ToString()) : "[" + string.Concat(variants.Select(v => Regex.Escape(v.ToString()))) + "]");
        }
        return sb.ToString();
    }

    [GeneratedRegex(@"[ \t]{2,}")]
    private static partial Regex Spaces();

    private static string CollapseSpaces(string s) => Spaces().Replace(s, " ");
}
