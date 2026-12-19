using PlanMi.Application.Booking;
using Xunit;

namespace PlanMi.UnitTests;

/// <summary>Tekrar gelen hasta: e-posta + ad eşleşmesi; ad farkında büyük/küçük harf, Türkçe İ/ı ve boşluk yok sayılır.</summary>
public class PatientMatchingTests
{
    [Theory]
    [InlineData("Ayşe Işık", "AYŞE IŞIK")]
    [InlineData("Ayşe Işık", "ayşe ışık")]
    [InlineData("İlker İnce", "ilker ince")]
    [InlineData("ILKER INCE", "ilker ince")]            // Türkçe klavyesiz yazım (I/i farkı)
    [InlineData("  Ayşe   Işık ", "Ayşe Işık")]
    [InlineData("Ayşe\tIşık", "Ayşe Işık")]
    [InlineData("Ayşe Işık", "Ays\u0327e Is\u0327ık")]   // ayrışık (NFD) ş
    public void Same_person_despite_case_turkish_i_and_spacing(string a, string b) => Assert.True(PatientMatching.SameName(a, b));

    [Theory]
    [InlineData("Ayşe Işık", "Mehmet Işık")]           // aynı e-postayı paylaşan aile üyesi
    [InlineData("Ayşe Işık", "Ayşe")]
    [InlineData("Ayşe Işık", "Ayse Isik")]              // ş/s farklı harftir
    [InlineData("", "")]
    [InlineData(" ", null)]
    public void Different_or_empty_names_do_not_match(string? a, string? b) => Assert.False(PatientMatching.SameName(a, b));

    [Fact]
    public void Normalized_form_is_lowercase_single_spaced()
    {
        Assert.Equal("ayşe işik", PatientMatching.NormalizeName("  AYŞE   IŞIK "));
        Assert.Equal("", PatientMatching.NormalizeName(null));
    }
}
