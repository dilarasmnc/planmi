using System.Net;
using System.Text;
using System.Text.Json;

namespace PlanMi.IntegrationTests;

/// <summary>3.8 güvenlik gözden geçirmesi: yanıt başlıkları ve hata yanıtlarında iç bilgi olmaması.</summary>
[Collection(ApiCollection.Name)]
public class SecurityTests(PlanMiFactory f)
{
    private readonly TestApi _api = new(f);

    [Fact]
    public async Task Api_responses_carry_security_headers_and_no_server_header()
    {
        var res = await _api.Anon().PostJson("/api/v1/auth/login", new { email = "yok@planmi.test", password = "Herhangi-123" });
        Assert.Equal("nosniff", res.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", res.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", res.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("default-src 'none'", res.Headers.GetValues("Content-Security-Policy").Single());
        Assert.True(res.Headers.CacheControl?.NoStore, "API yanıtı önbelleğe alınmamalı");
        Assert.False(res.Headers.Contains("Server"));
    }

    [Fact]
    public async Task Malformed_json_error_does_not_leak_internal_details()
    {
        var res = await _api.Anon().PostAsync("/api/v1/auth/login",
            new StringContent("{\"email\": 12, \"password\": ", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var body = await res.Content.ReadAsStringAsync();
        Assert.Equal("validation.invalidRequest", await res.ErrorCode());
        foreach (var leak in new[] { "PlanMi.", "LineNumber", "BytePositionInLine", "System.", "JSON value" })
            Assert.DoesNotContain(leak, body);
        var fields = JsonDocument.Parse(body).RootElement.GetProperty("fields");
        Assert.All(fields.EnumerateObject(), p => Assert.DoesNotContain("$", p.Name));
    }
}
