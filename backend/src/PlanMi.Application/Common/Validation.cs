using System.Text.RegularExpressions;

namespace PlanMi.Application.Common;

public static partial class Validate
{
    private static readonly HashSet<string> ReservedSlugs =
        ["admin", "api", "panel", "login", "giris", "klinik", "randevu", "app", "www", "planmi", "static", "files", "health"];

    public static string Required(string? value, string field, int max)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) throw new ValidationAppException("validation.required", $"{field} is required",
            new Dictionary<string, string[]> { [field] = ["validation.required"] });
        if (v.Length > max) throw new ValidationAppException("validation.tooLong", $"{field} is too long",
            new Dictionary<string, string[]> { [field] = ["validation.tooLong"] });
        return v;
    }

    public static string? Optional(string? value, string field, int max)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        if (v.Length > max) throw new ValidationAppException("validation.tooLong", $"{field} is too long",
            new Dictionary<string, string[]> { [field] = ["validation.tooLong"] });
        return v;
    }

    public static string Email(string? value, string field = "email")
    {
        if (!Security.IsValidEmail(value)) throw new ValidationAppException("validation.email", "Invalid email",
            new Dictionary<string, string[]> { [field] = ["validation.email"] });
        return value!.Trim();
    }

    /// <summary>Slug: küçük harf, rakam ve tire; 3–60 karakter; rezerve kelime olamaz.</summary>
    public static string Slug(string? value)
    {
        var v = value?.Trim().ToLowerInvariant() ?? "";
        if (!SlugRegex().IsMatch(v) || ReservedSlugs.Contains(v))
            throw new ValidationAppException("validation.slug", "Invalid slug",
                new Dictionary<string, string[]> { ["slug"] = ["validation.slug"] });
        return v;
    }

    public static string TimeZone(string? value)
    {
        var v = string.IsNullOrWhiteSpace(value) ? "Europe/Istanbul" : value.Trim();
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(v, out _))
            throw new ValidationAppException("validation.timeZone", "Invalid time zone");
        return v;
    }

    /// <summary>Telefon: rakam, boşluk, +, -, ( ) içerebilir; 7–15 rakam. Kaydedilen değer kırpılmış girdidir.</summary>
    public static string Phone(string? value, string field = "phone")
    {
        var v = value?.Trim() ?? "";
        var digits = v.Count(char.IsAsciiDigit);
        if (!PhoneRegex().IsMatch(v) || digits is < 7 or > 15)
            throw new ValidationAppException("validation.phone", "Invalid phone",
                new Dictionary<string, string[]> { [field] = ["validation.phone"] });
        return v;
    }

    [GeneratedRegex(@"^\+?[0-9 ()\-]{7,24}$")]
    private static partial Regex PhoneRegex();

    [GeneratedRegex("^[a-z0-9](?:[a-z0-9-]{1,58})[a-z0-9]$")]
    private static partial Regex SlugRegex();
}
