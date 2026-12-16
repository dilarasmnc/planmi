namespace PlanMi.Domain.Common;

/// <summary>
/// İki dilli içerik. EF'de owned type olarak "Alan_Tr" ve "Alan_En" NVARCHAR sütunlarına eşlenir.
/// </summary>
public class LocalizedText
{
    public string? Tr { get; set; }
    public string? En { get; set; }

    public string? Get(Enums.Language lang) =>
        lang == Enums.Language.En ? (string.IsNullOrWhiteSpace(En) ? Tr : En) : (string.IsNullOrWhiteSpace(Tr) ? En : Tr);
}
