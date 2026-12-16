namespace PlanMi.Api.Auth;

public sealed class JwtOptions
{
    public string Issuer { get; set; } = "planmi-api";
    public string Audience { get; set; } = "planmi-clients";
    public string SigningKey { get; set; } = "";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 14;
    public int ViewSessionMinutes { get; set; } = 30;
}

public static class PlanMiClaims
{
    public const string Subject = "sub";
    public const string Role = "role";
    public const string ClinicId = "clinic_id";
    public const string Name = "name";
    public const string Email = "email";
    /// <summary>Yalnızca süper admin görüntüleme oturumunda: "readonly" | "edit".</summary>
    public const string ViewMode = "view_mode";
}

public static class Policies
{
    /// <summary>Platform token'ı ile süper admin (görüntüleme oturumu DEĞİL).</summary>
    public const string SuperAdmin = "SuperAdmin";
    /// <summary>Klinik personeli (yönetici, hekim, sekreter) veya kliniği görüntüleyen süper admin.</summary>
    public const string ClinicStaff = "ClinicStaff";
    /// <summary>Klinik yöneticisi veya kliniği görüntüleyen süper admin.</summary>
    public const string ClinicAdmin = "ClinicAdmin";
    /// <summary>Klinik yöneticisi veya sekreter (tüm hekimler adına randevu) ya da görüntüleyen süper admin.</summary>
    public const string FrontDesk = "FrontDesk";
}
