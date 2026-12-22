using PlanMi.Domain.Enums;
using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Ai;
using PlanMi.Infrastructure.Ai;
using Testcontainers.MsSql;

namespace PlanMi.IntegrationTests;

/// <summary>Gerçek SQL Server (Testcontainers) üzerinde tüm API. E-postalar bellekte yakalanır.</summary>
public sealed class PlanMiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string SuperAdminEmail = "root@planmi.test";
    public const string SuperAdminPassword = "Root-Password-123";

    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
    public CapturingSender Emails { get; } = new();
    /// <summary>Test SQL Server'ının bağlantı dizesi (ayrı ortam/veritabanıyla açılış testleri için).</summary>
    public string ConnectionString => _sql.GetConnectionString();
    /// <summary>Dış servise gitmeyen AI: istekleri kaydeder, istenirse hata verir (kesinti senaryosu).</summary>
    public RecordingAi Ai { get; } = new();

    public async Task InitializeAsync()
    {
        await _sql.StartAsync();
        _ = Server; // host'u başlat (migration + seed)
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _sql.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", _sql.GetConnectionString());
        builder.UseSetting("Jwt:SigningKey", "test-signing-key-that-is-long-enough-1234567890");
        builder.UseSetting("Jwt:Issuer", "planmi-test");
        builder.UseSetting("Jwt:Audience", "planmi-test");
        builder.UseSetting("Seed:SuperAdminEmail", SuperAdminEmail);
        builder.UseSetting("Seed:SuperAdminPassword", SuperAdminPassword);
        builder.UseSetting("App:PublicWebUrl", "http://web.test");
        builder.UseSetting("Cors:AllowedOrigins", "http://web.test");
        builder.UseSetting("Storage:LocalDisk:RootPath", Path.Combine(Path.GetTempPath(), "planmi-test-uploads"));
        // Testler tek "IP"den çok istek atar; limitler yükseltilir (limit davranışı ayrı testte).
        builder.UseSetting("RateLimits:AuthPerMinute", "100000");
        builder.UseSetting("RateLimits:PublicPerMinute", "100000");
        builder.UseSetting("RateLimits:RefreshPerMinute", "100000");
        builder.UseSetting("RateLimits:OtpPerHour", "100000");
        builder.UseSetting("RateLimits:BookingPerHour", "100000");
        builder.UseSetting("RateLimits:AiPerHour", "100000");
        builder.UseSetting("RateLimits:AiContentPerHour", "100000");
        builder.UseSetting("Ai:Provider", "Fake");
        builder.ConfigureServices(s =>
        {
            s.RemoveAll<INotificationSender>();
            s.AddSingleton<INotificationSender>(Emails);
            s.RemoveAll<IAiProvider>();
            s.AddSingleton<IAiProvider>(Ai);
        });
    }

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
}

public sealed class RecordingAi : IAiProvider
{
    private readonly FakeAiProvider _inner = new();
    public ConcurrentQueue<AiRequest> Requests { get; } = new();
    /// <summary>Doluysa sonraki çağrılar bu yanıtı döndürür (ör. yönlendirmeye "uyan" model taklidi).</summary>
    public string? ScriptedResponse { get; set; }
    public bool Fail { get; set; }
    public string Name => "Recording";

    public Task<string> CompleteJsonAsync(AiRequest request, CancellationToken ct)
    {
        Requests.Enqueue(request);
        if (Fail) throw new AiUnavailableException("test outage");
        return ScriptedResponse is { } r ? Task.FromResult(r) : _inner.CompleteJsonAsync(request, ct);
    }

    public void Reset() { Requests.Clear(); ScriptedResponse = null; Fail = false; }
}

public sealed class CapturingSender : INotificationSender
{
    public ConcurrentQueue<OutgoingMessage> Sent { get; } = new();
    public NotificationChannel Channel => NotificationChannel.Email;
    /// <summary>Doluysa gönderim bu hatayla başarısız olur (bildirim kuyruğu testleri).</summary>
    public Func<OutgoingMessage, Exception?>? FailWith { get; set; }
    public Task SendAsync(OutgoingMessage message, CancellationToken ct = default)
    {
        if (FailWith?.Invoke(message) is { } ex) throw ex;
        Sent.Enqueue(message);
        return Task.CompletedTask;
    }

    public string? LastTokenFor(string email)
    {
        var msg = Sent.LastOrDefault(m => m.Recipient.Equals(email, StringComparison.OrdinalIgnoreCase));
        if (msg is null) return null;
        var m = Regex.Match(msg.TextBody, @"token=([A-Za-z0-9_\-%]+)");
        return m.Success ? Uri.UnescapeDataString(m.Groups[1].Value) : null;
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<PlanMiFactory> { public const string Name = "api"; }

public static class HttpExtensions
{
    public static async Task<T> ReadAs<T>(this HttpResponseMessage res) =>
        (await res.Content.ReadFromJsonAsync<T>(PlanMiFactory.Json))!;

    public static Task<HttpResponseMessage> PostJson(this HttpClient c, string url, object body) =>
        c.PostAsJsonAsync(url, body, PlanMiFactory.Json);

    public static Task<HttpResponseMessage> PutJson(this HttpClient c, string url, object body) =>
        c.PutAsJsonAsync(url, body, PlanMiFactory.Json);

    public static HttpClient WithToken(this HttpClient c, string token)
    {
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    public static async Task<string?> ErrorCode(this HttpResponseMessage res)
    {
        var doc = await res.Content.ReadFromJsonAsync<JsonElement>();
        return doc.TryGetProperty("errorCode", out var e) ? e.GetString() : null;
    }
}
