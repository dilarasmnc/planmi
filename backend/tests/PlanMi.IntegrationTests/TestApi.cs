using System.Net;
using System.Text.Json;

namespace PlanMi.IntegrationTests;

public sealed record LoginResult(string AccessToken, string RefreshToken, JsonElement User);

/// <summary>Testlerde sık kullanılan akışlar: giriş, klinik oluşturma, davet edilen kullanıcının şifresini belirleme.</summary>
public sealed class TestApi(PlanMiFactory f)
{
    public HttpClient Anon() => f.CreateClient();

    public async Task<LoginResult> Login(string email, string password)
    {
        var res = await Anon().PostJson("/api/v1/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.ReadAs<LoginResult>();
    }

    public async Task<HttpClient> As(string email, string password) => Anon().WithToken((await Login(email, password)).AccessToken);

    public async Task<HttpClient> AsSuperAdmin() =>
        Anon().WithToken((await Login(PlanMiFactory.SuperAdminEmail, PlanMiFactory.SuperAdminPassword)).AccessToken);

    public static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..(prefix.Length + 9)];

    /// <summary>Klinik + yöneticisini oluşturur, davet linkiyle şifre belirler.</summary>
    public async Task<(Guid ClinicId, string AdminEmail, string Password)> CreateClinicWithAdmin()
    {
        var sa = await AsSuperAdmin();
        var slug = Unique("klinik");
        var email = $"{slug}@clinic.test";
        var res = await sa.PostJson("/api/v1/admin/clinics", new
        {
            name = "Test Diş " + slug, slug, adminFullName = "Klinik Yönetici", adminEmail = email,
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await res.ReadAs<JsonElement>();
        var password = await AcceptInvitation(email);
        return (body.GetProperty("clinicId").GetGuid(), email, password);
    }

    public async Task<string> AcceptInvitation(string email)
    {
        var token = f.Emails.LastTokenFor(email) ?? throw new InvalidOperationException("No email for " + email);
        const string password = "Yeni-Sifre-2026";
        var res = await Anon().PostJson("/api/v1/auth/reset-password", new { token, newPassword = password });
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        return password;
    }

    public async Task<(Guid Id, string Email, string Password)> CreateStaff(HttpClient clinicAdmin, string role)
    {
        var email = $"{Unique(role.ToLowerInvariant())}@clinic.test";
        var res = await clinicAdmin.PostJson("/api/v1/clinic/staff", new { fullName = "Personel " + role, email, role });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var id = (await res.ReadAs<JsonElement>()).GetProperty("userId").GetGuid();
        return (id, email, await AcceptInvitation(email));
    }
}
