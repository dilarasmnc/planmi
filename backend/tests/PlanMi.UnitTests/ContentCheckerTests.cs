using System.Text.RegularExpressions;
using PlanMi.Application.Ai;

namespace PlanMi.UnitTests;

/// <summary>Yasak ifade denetimi: TR/EN, büyük/küçük harf ve Türkçe karakterden bağımsız; asıl metindeki ifadeyi gösterir.</summary>
public class ContentCheckerTests
{
    [Theory]
    [InlineData("Tedavilerimiz GARANTİLİDİR.", "guarantee", "GARANTİLİDİR")]
    [InlineData("%100 başarı oranı", "guarantee", "%100")]
    [InlineData("Yüzde yüz memnuniyet", "guarantee", "Yüzde yüz")]
    [InlineData("Risksiz implant", "guarantee", "Risksiz")]
    [InlineData("Guaranteed results", "guarantee", "Guaranteed")]
    [InlineData("İstanbul'un en iyi kliniği", "superlative", "en iyi")]
    [InlineData("En-iyi hekimler", "superlative", "En-iyi")]
    [InlineData("Sektörün lideri değil, lider kliniğiz", "superlative", "lider")]
    [InlineData("The best dental clinic", "superlative", "best")]
    [InlineData("A leading dental clinic in Istanbul", "superlative", "leading dental")]
    [InlineData("Uygun fiyatlarla", "price", "fiyatlarla")]
    [InlineData("Ücretsiz muayene", "price", "Ücretsiz")]
    [InlineData("Bu ay indirim kampanyası", "price", "indirim")]
    [InlineData("Taksit imkânı", "price", "Taksit")]
    [InlineData("Free consultation for new patients", "price", "Free consultation")]
    [InlineData("Ağrısız tedavi", "painless", "Ağrısız")]
    [InlineData("acısız diş çekimi", "painless", "acısız")]
    [InlineData("Pain-free treatment", "painless", "Pain-free")]
    [InlineData("Hastalarımıza teşekkür ederiz", "testimonial", "teşekkür")]
    [InlineData("Memnuniyetiniz bizim için önemli", "testimonial", "Memnuniyetiniz")]
    [InlineData("Read our patient reviews", "testimonial", "patient reviews")]
    [InlineData("Satisfied patients", "testimonial", "Satisfied")]
    [InlineData("Tedavi öncesi ve sonrası fotoğraflar", "beforeAfter", "öncesi ve sonrası")]
    [InlineData("Before and after photos", "beforeAfter", "Before and after")]
    [InlineData("Kalıcı bir çözümdür", "guarantee", "Kalıcı")]
    [InlineData("An implant is a permanent post", "guarantee", "permanent")]
    [InlineData("Kanal tedavisi ağrı yapmaz.", "painless", "ağrı yapmaz")]
    [InlineData("İşlem sırasında ağrı hissetmezsiniz", "painless", "ağrı hissetmezsiniz")]
    [InlineData("Bu işlem acıtmaz", "painless", "acıtmaz")]
    [InlineData("The procedure should not cause pain", "painless", "should not cause pain")]
    [InlineData("It should not hurt", "painless", "should not hurt")]
    [InlineData("It doesn't hurt", "painless", "doesn't hurt")]
    [InlineData("You won't feel any pain", "painless", "won't feel any pain")]
    [InlineData("Treatment without pain", "painless", "without pain")]
    public void Flags_prohibited_phrases(string text, string category, string shown)
    {
        var found = ContentChecker.Find(text);
        Assert.Contains(found, x => x.Category == category && x.Text == shown);
    }

    [Theory]
    [InlineData("Kliniğimizde implant ve kanal tedavisi yapılmaktadır.")]
    [InlineData("Size en uygun tedavi planı muayenede belirlenir.")]   // "en uygun fiyat" değil
    [InlineData("Randevu için bizi arayabilirsiniz.")]
    [InlineData("Feel free to call us.")]                              // "free" tek başına fiyat değil
    [InlineData("Gum disease can be leading to tooth loss.")]          // "leading" tek başına üstünlük değil
    [InlineData("We offer implant and root canal treatment.")]
    [InlineData("Hekimimiz 10 yıldır endodonti alanında çalışmaktadır.")]
    [InlineData("Kalıcı dişler altı yaş civarında çıkmaya başlar.")]
    [InlineData("Permanent teeth start to appear around the age of six.")]
    [InlineData("Ağrı olursa hekiminize danışın.")]
    [InlineData("Tell your dentist if you feel pain.")]
    [InlineData("")]
    [InlineData(null)]
    public void Ignores_plain_informative_text(string? text) => Assert.Empty(ContentChecker.Find(text));

    private static readonly (string?, string)[] Dentists =
        [("Dt.", "Elif Kaya"), ("Dr. Dt.", "Mehmet Arslan"), ("Dt.", "Zeynep Çelik"), (null, "Can Arslan")];

    [Theory]
    [InlineData("Dr. Elif Kaya works here.", "Dr. Elif Kaya")]
    [InlineData("Dr Dt. ELİF KAYA", "Dr Dt. ELİF KAYA")]
    [InlineData("Meet Doctor Zeynep Çelik.", "Doctor Zeynep Çelik")]
    [InlineData("Doktor Çelik ortodonti ile ilgilenir.", "Doktor Çelik")]
    [InlineData("Dr. Can Arslan", "Dr. Can Arslan")]                  // unvanı kayıtlı değil
    public void Flags_doctor_title_when_the_record_says_dentist(string text, string shown) =>
        Assert.Equal([new ContentFinding("title", shown)], ContentChecker.FindTitleMismatches(text, Dentists));

    [Theory]
    [InlineData("Dt. Elif Kaya ve Dr. Dt. Mehmet Arslan")]
    [InlineData("Dr. Mehmet Arslan")]
    [InlineData("Dr. Arslan")]                                        // aynı soyadlı "Dr." var: belirsiz, uyarı yok
    [InlineData("Dr. Başka Biri")]
    [InlineData("")]
    [InlineData(null)]
    public void Accepts_recorded_titles(string? text) => Assert.Empty(ContentChecker.FindTitleMismatches(text, Dentists));

    [Fact]
    public void Each_finding_is_reported_once_and_in_list_order()
    {
        var found = ContentChecker.Find("En iyi klinik. en iyi hekim. Ağrısız ve garantili.");
        Assert.Equal(["guarantee", "superlative", "painless"], found.Select(f => f.Category));
    }

    [Fact]
    public void Folding_keeps_length_so_original_text_can_be_shown()
    {
        const string s = "İŞ'te ÇOK ağrısız, %100!";
        Assert.Equal(s.Length, ContentChecker.Fold(s).Length);
        Assert.Equal("is te cok agrisiz  %100 ", ContentChecker.Fold(s));
    }

    [Fact]
    public void Phrase_list_is_the_single_source_and_compiles()
    {
        Assert.Equal(["guarantee", "superlative", "price", "painless", "testimonial", "beforeAfter"],
            ProhibitedPhrases.Categories.Select(c => c.Key));
        foreach (var p in ProhibitedPhrases.Categories.SelectMany(c => c.Phrases))
        {
            _ = new Regex(p);
            Assert.Equal(p, p.ToLowerInvariant()); // katlanmış (küçük, ASCII) yazılmalı
            Assert.DoesNotMatch("[çğıöşü]", p);
        }
    }
}
