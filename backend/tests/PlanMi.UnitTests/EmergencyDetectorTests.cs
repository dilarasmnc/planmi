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
    [InlineData("My gums won't stop bleeding", "bleeding")]
    [InlineData("I have a fever and toothache", "fever")]
    [InlineData("I fell and my tooth broke", "broken")]
    [InlineData("I fell off my bike", "trauma")]
    [InlineData("My tooth fell out", "broken")]
    [InlineData("The tooth was knocked out in an accident", "trauma")]
    [InlineData("Unbearable pain since yesterday", "severePain")]
    [InlineData("I have difficulty breathing", "airway")]
    [InlineData("I can't swallow", "airway")]
    [InlineData("Şiddetli bir ağrı var", "severePain")]
    // Kanama yalnızca niteleyiciyle acil: durmuyor / geçmiyor / çekimden sonra / çok
    [InlineData("Diş çekiminden sonra kanıyor", "bleeding")]
    [InlineData("Dün diş çektirdim, hâlâ kanıyor", "bleeding")]
    [InlineData("Diş etim çok kanıyor", "bleeding")]
    [InlineData("Kanama bir türlü geçmiyor", "bleeding")]
    [InlineData("Fırçalarken kanadı ve kanama durmuyor", "bleeding")]    // fırçalama bağlamı + durmuyor → acil
    [InlineData("Bleeding after tooth extraction", "bleeding")]
    [InlineData("Brushing made my gums bleed and it won't stop", "bleeding")]
    [InlineData("Heavy bleeding from my gum", "bleeding")]
    // Olumsuzluk yalnızca kendi belirtisini etkiler
    [InlineData("Ateşim yok ama yüzüm şişti", "swelling")]
    [InlineData("Ateşim var, şişlik yok", "fever")]
    [InlineData("Yüzüm şişti ve ağrı yok", "swelling")]                // "ağrı" belirti listesinde değil → şişlik olumsuzlanmaz
    [InlineData("No fever, but my face is swollen", "swelling")]
    [InlineData("I have no idea why my face is swollen", "swelling")]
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
    // Fırçalarken / diş ipi kullanırken diş eti kanaması acil değil (onaylı)
    [InlineData("Fırçalarken diş etim kanıyor")]
    [InlineData("Diş ipi kullanırken diş etlerim kanıyor")]
    [InlineData("Dişlerimi fırçalarken çok kanıyor")]                  // "çok" fırçalama bağlamında yetmez
    [InlineData("My gums bleed when I brush")]
    [InlineData("My gums bleed a lot when flossing")]
    // Niteleyicisiz kanama acil değil
    [InlineData("Diş etim kanıyor")]
    [InlineData("My gums are bleeding")]
    // Basit olumsuzluklar
    [InlineData("Ateşim yok")]
    [InlineData("Ateşim de yok, sadece hassasiyet var")]
    [InlineData("Şişlik yok")]
    [InlineData("Şişlik ya da ateş yok, kontrol istiyorum")]
    [InlineData("Kanama yok")]
    [InlineData("Yanağım şişmedi")]
    [InlineData("No fever")]
    [InlineData("No swelling")]
    [InlineData("I don't have a fever")]
    [InlineData("No fever or swelling, just a check-up")]
    [InlineData("My face is not swollen")]
    [InlineData("")]
    [InlineData(null)]
    public void Ignores_routine_complaints(string? text) => Assert.False(EmergencyDetector.IsEmergency(text));

    [Fact]
    public void Keyword_list_is_the_single_source_and_every_rule_compiles()
    {
        Assert.Equal(
            ["swelling", "bleeding", "fever", "trauma", "broken", "severePain", "airway", "abscess"],
            EmergencyKeywords.Rules.Select(r => r.Category));
        foreach (var r in EmergencyKeywords.Rules)
        {
            Assert.NotEmpty(r.Terms);
            Assert.True(r.EvenIn is null || r.NotIn is not null, $"{r.Category}: EvenIn yalnızca NotIn ile anlamlı");
        }
    }

    [Fact]
    public void Folding_handles_turkish_letters_and_apostrophes() =>
        Assert.Equal("disim kirildi agriyor", EmergencyDetector.Fold("Diş'im KIRILDI, ağrıyor!"));
}
