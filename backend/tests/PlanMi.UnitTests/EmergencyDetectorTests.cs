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
    // Gerçek AI testinde kaçan ifadeler (31.12.2026) ve benzerleri
    [InlineData("Nefes almakta zorlanıyorum", "airway")]
    [InlineData("Nefes alırken çok zorlanıyorum", "airway")]
    [InlineData("Nefes almam zor", "airway")]
    [InlineData("Nefesim daralıyor", "airway")]
    [InlineData("Nefes almakta güçlük çekiyorum", "airway")]
    [InlineData("Yutkunurken çok zorlanıyorum", "airway")]
    [InlineData("Yutkunmakta güçlük çekiyorum", "airway")]
    [InlineData("Yutarken zorluk çekiyorum", "airway")]
    [InlineData("Boğazım şişiyor gibi, boğulacak gibiyim", "airway")]
    [InlineData("Ağzım açılmıyor", "airway")]
    [InlineData("It is hard to breathe", "airway")]
    [InlineData("I am struggling to breathe", "airway")]
    [InlineData("It is painful to swallow", "airway")]
    [InlineData("My jaw is locked", "airway")]
    [InlineData("Yüzüm davul gibi oldu", "swelling")]
    [InlineData("Yanağım balon gibi, gözüm kapanıyor", "swelling")]
    [InlineData("My cheek is puffy and hot", "swelling")]
    [InlineData("My cheek feels hot", "swelling")]
    [InlineData("Diş etimden iltihap akıyor", "abscess")]
    [InlineData("Dişimin dibinden iltihap geliyor", "abscess")]
    [InlineData("Diş etimden irin akıyor", "abscess")]
    [InlineData("Something is oozing from my gum", "abscess")]
    [InlineData("Çocuğum merdivenden düştü, dişi içeri gömüldü", "trauma")]
    [InlineData("Oğlum parkta düştü, dişi sallanıyor", "trauma")]
    [InlineData("Dişim içeri girdi", "trauma")]
    [InlineData("Dişim yerinden oynadı", "trauma")]
    [InlineData("My tooth is loose after a fall", "trauma")]
    [InlineData("My son fell and his tooth is loose", "trauma")]
    [InlineData("She fell from her bike", "trauma")]
    [InlineData("His tooth was pushed in", "trauma")]
    [InlineData("Ağrıdan duramıyorum, ağrı kesici fayda etmiyor", "severePain")]
    [InlineData("Ağrı kesici işe yaramıyor", "severePain")]
    [InlineData("İlaçlar hiç fayda etmedi", "severePain")]
    [InlineData("Ağrı kesicilere rağmen geçmiyor", "severePain")]
    [InlineData("I am in agony", "severePain")]
    [InlineData("Painkillers do not help", "severePain")]
    [InlineData("The painkillers aren't working", "severePain")]
    [InlineData("Ibuprofen doesn't help anymore", "severePain")]
    [InlineData("My tooth got chipped when I bit a stone", "broken")]
    [InlineData("I chipped my front tooth", "broken")]
    [InlineData("Uyuşukluk geçmedi, dudağımı hissetmiyorum", "numbness")]
    [InlineData("Dilimde uyuşma var", "numbness")]
    [InlineData("My lip is still numb", "numbness")]
    [InlineData("I can't feel my chin", "numbness")]
    [InlineData("Dişim kırık", "broken")]
    [InlineData("Çenemde kırık, dolgum da düştü", "broken")]
    [InlineData("Kırık bir dolgum var, yüzüm de şişti", "swelling")]
    [InlineData("Dişim eski, kaza geçirdim", "trauma")]
    [InlineData("Eski kazadan kalan dişim bugün kırıldı", "broken")]
    [InlineData("Dişim kırıldı ama acelesi yok", "broken")]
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
    // Gereksiz uyarı vermemesi gerekenler (31.12.2026)
    [InlineData("Kırık bir dolgum var, acelesi yok")]
    [InlineData("Eski kazadan kalan dişimi yaptırmak istiyorum")]
    [InlineData("Çocuğumun dolgusu düştü")]
    [InlineData("Kızım için kontrol istiyorum, süt dişi düştü")]
    [InlineData("Dolgum yerinden oynadı")]
    [InlineData("Diş eti iltihabı için kontrol istiyorum")]
    [InlineData("Gömülü yirmilik dişim için muayene istiyorum")]
    [InlineData("Uyuşturma iğnesi yapılıyor mu")]
    [InlineData("Nefesim kötü kokuyor")]
    [InlineData("Nefes almakta zorluk yok, kontrol istiyorum")]
    [InlineData("Yutkunurken zorlanmıyorum")]
    [InlineData("Uyuşukluk yok")]
    [InlineData("İlaç kullanıyorum, kontrol istiyorum")]
    [InlineData("My crown fell off")]
    [InlineData("My appointment was pushed back")]
    [InlineData("My filling fell out after lunch")]
    [InlineData("No trouble swallowing, just a check-up")]
    [InlineData("Will I get a numbing injection?")]
    [InlineData("Dişim sallanıyor")]
    [InlineData("")]
    [InlineData(null)]
    public void Ignores_routine_complaints(string? text) => Assert.False(EmergencyDetector.IsEmergency(text));

    [Fact]
    public void Keyword_list_is_the_single_source_and_every_rule_compiles()
    {
        Assert.Equal(
            ["swelling", "bleeding", "fever", "trauma", "broken", "severePain", "airway", "abscess", "numbness"],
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
