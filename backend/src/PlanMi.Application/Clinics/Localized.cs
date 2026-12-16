using PlanMi.Application.Common;
using PlanMi.Domain.Common;

namespace PlanMi.Application.Clinics;

internal static class Localized
{
    /// <summary>İki dilli alanı doğrular; required ise en az bir dil (TR veya EN) dolu olmalı.</summary>
    public static LocalizedText Clean(LocalizedText? v, string field, int max, bool required = false)
    {
        var r = new LocalizedText
        {
            Tr = Validate.Optional(v?.Tr, $"{field}.tr", max),
            En = Validate.Optional(v?.En, $"{field}.en", max),
        };
        if (required && r.Tr is null && r.En is null)
            throw new ValidationAppException("validation.required", $"{field} required",
                new Dictionary<string, string[]> { [field] = ["validation.required"] });
        return r;
    }

    public static LocalizedText Copy(LocalizedText v) => new() { Tr = v.Tr, En = v.En };
}
