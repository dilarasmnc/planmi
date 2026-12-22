using PlanMi.Application.Consent;
using PlanMi.Domain.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.UnitTests;

public class ConsentTemplateTests
{
    private static Clinic Clinic(string? email = "info@k.example") => new()
    {
        Name = "Gülüş Diş", Address = "Moda Cd. 1", District = "Kadıköy", City = "İstanbul", Phone = "0216 000 00 00",
        Email = email, PatientDataRetentionMonths = 120, ComplaintRetentionDays = 365,
    };

    [Theory]
    [InlineData(ConsentTextKind.InformationNotice)]
    [InlineData(ConsentTextKind.ExplicitConsent)]
    public void Templates_use_only_known_fields_in_both_languages_and_render_completely(ConsentTextKind kind)
    {
        var t = ConsentTemplates.For(kind);
        Assert.Empty(ConsentTemplates.UnknownFields(t.Tr));
        Assert.Empty(ConsentTemplates.UnknownFields(t.En));
        var r = ConsentTemplates.Render(t, Clinic());
        Assert.DoesNotContain("{", r.Tr);
        Assert.DoesNotContain("{", r.En);
        Assert.Contains("Gülüş Diş", r.Tr);
        Assert.True(ConsentTemplates.IsTemplate(kind, t));
        Assert.True(t.Tr!.Length < ConsentTemplates.MaxBodyLength && t.En!.Length < ConsentTemplates.MaxBodyLength);
    }

    [Fact]
    public void Render_fills_fields_and_marks_missing_values()
    {
        const string body = "{klinik_adi} | {klinik_adresi} | {klinik_telefonu} | {klinik_eposta} | {hasta_verisi_saklama_ay} | {sikayet_saklama_gun} | {yedek_saklama_gun}";
        Assert.Equal("Gülüş Diş | Moda Cd. 1, Kadıköy / İstanbul | 0216 000 00 00 | — | 120 | 365 | 7",
            ConsentTemplates.Render(body, Clinic(email: null), Language.Tr));
        var noAddress = Clinic();
        noAddress.Address = null; noAddress.District = null;
        Assert.Equal("İstanbul", ConsentTemplates.Render("{klinik_adresi}", noAddress, Language.Tr));
    }

    [Fact]
    public void Unknown_fields_are_detected_including_turkish_typos()
    {
        Assert.Equal(["klinik_adı", "adres"], ConsentTemplates.UnknownFields("{klinik_adı} {adres} {klinik_adi} {klinik_adı}"));
        Assert.Empty(ConsentTemplates.UnknownFields("Süslü parantez { boşluklu } kullanımı serbest"));
        Assert.Empty(ConsentTemplates.UnknownFields(null));
    }

    [Fact]
    public void Empty_english_falls_back_and_edited_text_is_not_template()
    {
        var r = ConsentTemplates.Render(new LocalizedText { Tr = "Metin {klinik_adi}", En = "  " }, Clinic());
        Assert.Equal("Metin Gülüş Diş", r.Tr);
        Assert.Null(r.En);
        var t = ConsentTemplates.For(ConsentTextKind.InformationNotice);
        Assert.False(ConsentTemplates.IsTemplate(ConsentTextKind.InformationNotice, new LocalizedText { Tr = t.Tr + " Ek.", En = t.En }));
        Assert.True(ConsentTemplates.IsTemplate(ConsentTextKind.InformationNotice, new LocalizedText { Tr = t.Tr!.Replace("\n", "\r\n") + "\n", En = t.En }));
    }
}
