using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PlanMi.Application.Booking;

/// <summary>
/// Tekrar gelen hasta eşleştirmesi (onaylı): aynı klinikte e-posta + ad birlikte eşleşirse mevcut kayıt kullanılır.
/// Ad karşılaştırmasında büyük/küçük harf, Türkçe İ/ı/I/i farkı ve boşluklar yok sayılır. Yalnızca e-postayla eşleşme yapılmaz
/// (aile aynı e-postayı paylaşabilir → farklı ad = yeni hasta).
/// </summary>
public static partial class PatientMatching
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    public static string NormalizeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var s = Whitespace().Replace(name.Normalize(NormalizationForm.FormC).Trim(), " ");
        // Türkçe kültürle küçült (İ→i, I→ı), sonra noktasız/noktalı farkını kaldır (ı→i) ve birleşik noktayı at.
        s = s.ToLower(Tr).Replace('ı', 'i').Replace("\u0307", "");
        return s;
    }

    public static bool SameName(string? a, string? b) => NormalizeName(a) == NormalizeName(b) && NormalizeName(a).Length > 0;
}
