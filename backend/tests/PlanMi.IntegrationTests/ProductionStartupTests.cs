using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;

namespace PlanMi.IntegrationTests;

/// <summary>
/// Canlı ortam (Production) açılışı (4.4): süper admin veritabanında varken <c>Seed__SuperAdmin*</c> değişkenleri silinmiş olsa da API
/// sorunsuz açılır ve süper admin girebilir; hiç süper admin yokken Seed değişkenleri olmadan açılmaz (varsayılan hesap yok).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ProductionStartupTests(PlanMiFactory f)
{
    private sealed class ProductionFactory(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            // Rehberdeki (docs/azure-deploy.md, 10a) canlı ayarların karşılığı; Seed__* yok (silinmiş).
            builder.UseSetting("Seed:SuperAdminEmail", "");
            builder.UseSetting("Seed:SuperAdminPassword", "");
            builder.UseSetting("Jwt:SigningKey", "production-test-signing-key-that-is-long-enough-123456");
            builder.UseSetting("Jwt:Issuer", "planmi-test");
            builder.UseSetting("Jwt:Audience", "planmi-test");
            builder.UseSetting("Cors:AllowedOrigins", "https://planmi-web.azurestaticapps.net");
            builder.UseSetting("App:PublicWebUrl", "https://planmi-web.azurestaticapps.net");
            builder.UseSetting("Jobs:AllowManualKvkkRun", "false");
            builder.UseSetting("Jobs:InProcessIntervalSeconds", "0");
            builder.UseSetting("Ai:Provider", "None");
            builder.UseSetting("ForwardedHeaders:Enabled", "true");
            builder.UseSetting("Storage:LocalDisk:RootPath", Path.Combine(Path.GetTempPath(), "planmi-prod-test-uploads"));
        }
    }

    [Fact]
    public async Task Production_starts_without_seed_variables_once_a_super_admin_exists()
    {
        await using var prod = new ProductionFactory(f.ConnectionString); // ortak test veritabanında süper admin zaten var
        var client = prod.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = PlanMiFactory.SuperAdminEmail, password = PlanMiFactory.SuperAdminPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Production_refuses_to_start_without_seed_variables_when_there_is_no_super_admin()
    {
        var empty = new SqlConnectionStringBuilder(f.ConnectionString) { InitialCatalog = "PlanMiProdEmpty_" + Guid.NewGuid().ToString("N")[..8] }.ConnectionString;
        await using var prod = new ProductionFactory(empty);
        var ex = Assert.Throws<InvalidOperationException>(() => prod.CreateClient());
        Assert.Contains("Seed__SuperAdminEmail", ex.Message);
    }
}
