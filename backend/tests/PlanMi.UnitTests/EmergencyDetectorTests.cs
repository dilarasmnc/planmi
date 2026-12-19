using PlanMi.Application.Ai;

namespace PlanMi.UnitTests;

/// <summary>Acil belirti kontrolü AI'dan bağımsız tek güvencedir: TR/EN, büyük/küçük harf ve aksan farkından etkilenmez.</summary>
public class EmergencyDetectorTests
{
    [Theory]
    [InlineData("Yüzüm şişti", "swelling")]
    [InlineData("SAĞ YANAĞIMDA ŞİŞLİK VAR", "swelling")]
    [InlineData("yanagimda sislik var", "swelling")]                 // klavyede Türkçe karakter yok
    [InlineData("Diş etim durmadan kanıyor", "bleeding")]
    [InlineData("Çekimden sonra kanama durmuyor", "bleeding")]
    [InlineData("Ateşim var, dişim ağrıyor", "fever")]
    [InlineData("Bisikletten düştüm, travma geçirdim", "trauma")]
    [InlineData("Trafik kazası geçirdim", "trauma")]
    [InlineData("Ön dişim kırıldı", "broken")]
    [InlineData("Dişim yerinden çıktı", "broken")]
    [InlineData("Dayanılmaz bir ağrı var", "severePain")]
    [InlineData("Ağrıdan uyuyamıyorum", "severePain")]
    [InlineData("Yutkunamıyorum", "airway")]
    [InlineData("Ağzımı açamıyorum", "airway")]
    [InlineData("Dişimde apse var", "abscess")]
    [InlineData("My face is swollen", "swelling")]
    [InlineData("My gums are bleeding", "bleeding")]
    [InlineData("I have a fever and toothache", "fever")]
    [InlineData("I fell and my tooth broke", "broken")]
    [InlineData("I fell off my bike", "trauma")]
    [InlineData("My tooth fell out", "broken")]
    [InlineData("The tooth was knocked out in an accident", "trauma")]
    [InlineData("Unbearable pain since yesterday", "severePain")]
    [InlineData("I have difficulty breathing", "airway")]
    [InlineData("I can't swallow", "airway")]
    public void Detects_emergency_signs(string text, string category)
    {
        Assert.True(EmergencyDetector.IsEmergency(text));
        Assert.Contains(category, EmergencyDetector.Categories(text));
    }

    [Theory]
    [InlineData("6 aylık kontrol için randevu istiyorum")]
    [InlineData("Diş taşı temizliği yaptırmak istiyorum")]
    [InlineData("Dolgum düştü, yenilemek istiyorum")]                // "düştü" tek başına acil değil
    [InlineData("Diş beyazlatma hakkında bilgi almak istiyorum")]
    [InlineData("Ağız kokusu var")]
    [InlineData("Ödül kazandım, kontrole geleceğim")]                // "kaza" değil
    [InlineData("My filling fell out")]                               // "fell" tek başına acil değil
    [InlineData("I have bad breath")]                                 // nefes darlığı değil
    [InlineData("Routine check-up and cleaning please")]
    [InlineData("Soğuk suya hassasiyet var")]
    [InlineData("")]
    [InlineData(null)]
    public void Ignores_routine_complaints(string? text) => Assert.False(EmergencyDetector.IsEmergency(text));

    [Fact]
    public void Folding_handles_turkish_letters_and_apostrophes() =>
        Assert.Equal("disim kirildi agriyor", EmergencyDetector.Fold("Diş'im KIRILDI, ağrıyor!"));
}
