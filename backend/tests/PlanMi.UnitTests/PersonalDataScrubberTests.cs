using PlanMi.Application.Ai;
using Xunit;
using S = PlanMi.Application.Ai.PersonalDataScrubber;

namespace PlanMi.UnitTests;

/// <summary>Şikâyet metni AI'a gitmeden önce kişisel bilgiler temizlenir (KVKK; yalnızca ayrı AI aktarım onayıyla gönderilir).</summary>
public class PersonalDataScrubberTests
{
    [Theory]
    [InlineData("Beni 0532 123 45 67'den arayın, dişim ağrıyor", "Beni [numara]'den arayın, dişim ağrıyor")]
    [InlineData("tel: +90 (532) 123-45-67", "tel: [numara]")]
    [InlineData("numaram 05321234567", "numaram [numara]")]
    [InlineData("İş: 0216 555 00 11 dahili 12", "İş: [numara] dahili 12")]
    [InlineData("sabit hat 555 00 11", "sabit hat [numara]")]
    [InlineData("TC 12345678901 ile kayıt", "TC [numara] ile kayıt")]
    [InlineData("kart 4111 1111 1111 1111 ile ödedim", "kart [numara] ile ödedim")]
    public void Phone_and_long_numbers_are_removed(string input, string expected) => Assert.Equal(expected, S.Scrub(input));

    [Theory]
    [InlineData("mail: ayse.kaya+dis@ornek.com.tr yazın", "mail: [e-posta] yazın")]
    [InlineData("AYSE@ORNEK.COM", "[e-posta]")]
    [InlineData("İletişim: şükrü@örnek.com", "İletişim: [e-posta]")]
    public void Email_addresses_are_removed(string input, string expected) => Assert.Equal(expected, S.Scrub(input));

    [Fact]
    public void Iban_dates_and_links_are_removed()
    {
        Assert.Equal("IBAN [IBAN] hesabım", S.Scrub("IBAN TR33 0006 1005 1978 6457 8413 26 hesabım"));
        Assert.Equal("doğum tarihim [tarih], ağrı [tarih]'ten beri", S.Scrub("doğum tarihim 12.03.1985, ağrı 1/12/26'ten beri"));
        Assert.Equal("röntgen: [bağlantı] bakın", S.Scrub("röntgen: https://drive.example.com/x?id=1 bakın"));
        Assert.Equal("[bağlantı]", S.Scrub("www.ornek.com/profil"));
    }

    [Fact]
    public void Patient_name_parts_are_removed_case_insensitively_in_turkish()
    {
        Assert.Equal("Ben [ad] [ad], [ad]'ın annesiyim", S.Scrub("Ben Ayşe Işık, AYŞE'ın annesiyim", "Ayşe Işık"));
        Assert.Equal("[ad] hanım için randevu", S.Scrub("ışık hanım için randevu", "Ayşe Işık"));
        Assert.Equal("İlknur değil [ad]", S.Scrub("İlknur değil İlkay", "İlkay Demir"));
        // Kelimenin parçası olan eşleşme değiştirilmez (ad "Can" → "Cankurtaran" korunur).
        Assert.Equal("Cankurtaran çağırdık, [ad] bayıldı", S.Scrub("Cankurtaran çağırdık, can bayıldı", "Can Ak"));
    }

    [Theory]
    [InlineData("3 gündür sol alt dişimde 38 derece ateşle birlikte ağrı var")]
    [InlineData("2 dolgum düştü, 10 yıl önce kanal tedavisi oldum")]
    [InlineData("Sabah 08:30'da başladı, 1-2 saat sürüyor")]
    [InlineData("12 ve 13 numaralı dişler hassas")]
    public void Medical_details_and_short_numbers_are_kept(string input) => Assert.Equal(input, S.Scrub(input));

    [Fact]
    public void Empty_input_and_whitespace_are_handled()
    {
        Assert.Equal("", S.Scrub(null));
        Assert.Equal("", S.Scrub("   "));
        Assert.Equal("ağrı [numara] var", S.Scrub("  ağrı   0532 123 45 67   var "));
    }

    [Fact]
    public void Placeholders_never_contain_original_digits_or_at_sign()
    {
        var output = S.Scrub("Ali Veli 0 (532) 111 22 33, ali@x.io, TR330006100519786457841326, 01.01.1990", "Ali Veli");
        Assert.DoesNotContain("@", output);
        Assert.DoesNotMatch(@"\d{3}", output);
        Assert.DoesNotContain("Ali", output);
    }
}
