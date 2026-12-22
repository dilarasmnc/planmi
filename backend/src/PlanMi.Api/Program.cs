using PlanMi.Jobs;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using PlanMi.Api.Auth;
using PlanMi.Api.Infrastructure;
using PlanMi.Application;
using PlanMi.Infrastructure;
using PlanMi.Infrastructure.Notifications;
using PlanMi.Infrastructure.Persistence;

DotEnv.LoadIfPresent();
var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
builder.WebHost.ConfigureKestrel(o => o.AddServerHeader = false); // sunucu yazılımı/sürümü yanıtlarda görünmez

// Tüm ayarlar ortam değişkenlerinden de okunur (ör. ConnectionStrings__Default, Jwt__SigningKey).
builder.Services.AddApplication(config);
builder.Services.AddInfrastructure(config);
builder.Services.AddPlanMiAuth(config);
builder.Services.AddJobs(); // bildirim kuyruğu (anında gönderim + zamanlanmış iş)
builder.Services.AddHostedService<InProcessJobRunner>();
builder.Services.AddPlanMiRateLimiting(config);
builder.Services.AddSingleton<PlanMi.Application.Ai.IAiQuota, AiQuota>();

builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
    .ConfigureApiBehaviorOptions(o => o.InvalidModelStateResponseFactory = ctx =>
    {
        // Ayrıştırıcı mesajları iç tip adlarını ve konum bilgisini içerir ("…PlanMi.Application.Auth.LoginRequest. Path: $.email
        // | LineNumber…"): yanıta yalnızca alan adı + genel kod gider, ayrıntı istemciye gösterilmez.
        var pd = new ProblemDetails { Status = 400, Title = "validation.invalidRequest" };
        pd.Extensions["errorCode"] = "validation.invalidRequest";
        pd.Extensions["fields"] = ctx.ModelState.Where(e => e.Value?.Errors.Count > 0)
            .Select(e => e.Key.TrimStart('$', '.'))
            .Where(k => k.Length > 0 && k.Length <= 64 && !k.Contains(' '))
            .Distinct()
            .ToDictionary(k => k, _ => new[] { "validation.invalid" });
        return new BadRequestObjectResult(pd);
    });
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<AppExceptionHandler>();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

// CORS: yalnızca izinli origin'ler (Cors__AllowedOrigins, virgülle ayrılmış).
var origins = (config["Cors:AllowedOrigins"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod()));

// Reverse proxy (App Service, nginx vb.) arkasında gerçek istemci IP'si (rate limit ve audit için).
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.ForwardLimit = 1;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

if (config.GetValue("ForwardedHeaders:Enabled", false)) app.UseForwardedHeaders();
app.UseMiddleware<SecurityHeadersMiddleware>();
if (!app.Environment.IsDevelopment()) app.UseHsts(); // yalnızca HTTPS isteklerinde gönderilir
app.UseExceptionHandler();
if (app.Environment.IsDevelopment()) app.MapOpenApi();

// LocalDisk depolama seçiliyse yüklenen dosyaları /files altında sun.
if ((config["Storage:Provider"] ?? "LocalDisk").Equals("LocalDisk", StringComparison.OrdinalIgnoreCase))
{
    var root = Path.GetFullPath(config["Storage:LocalDisk:RootPath"] ?? "./uploads");
    Directory.CreateDirectory(root);
    app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(root), RequestPath = "/files" });
}

app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<SuperAdminViewSessionMiddleware>();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");

// Yapılandırma hatası (ör. SMTP kullanıcı adı var, şifre yok; AI sağlayıcısı seçili ama anahtarı yok) veritabanına dokunmadan, anlaşılır mesajla durdurur.
// ValidateOnStart tek başına app.Run()'da çalışır; migration'dan önce yakalamak için burada açıkça okunur.
_ = app.Services.GetRequiredService<IOptions<EmailOptions>>().Value;
_ = app.Services.GetRequiredService<IOptions<PlanMi.Infrastructure.Ai.AiOptions>>().Value;

// Demo kliniği: `dotnet run --project backend/src/PlanMi.Api -- seed-demo`. Development'ta veya açık izinle (Demo__AllowSeed=true +
// Demo__Password; DemoSeedPolicy). Sunucu başlatılmaz.
if (args.Contains("seed-demo"))
{
    string demoPassword;
    try
    {
        demoPassword = PlanMi.Infrastructure.Demo.DemoSeedPolicy.ResolvePassword(app.Environment.IsDevelopment(),
            config.GetValue("Demo:AllowSeed", false), config["Demo:Password"]);
    }
    catch (InvalidOperationException e)
    {
        Console.Error.WriteLine($"{e.Message} (ortam: {app.Environment.EnvironmentName}). Hiçbir şey değiştirilmedi.");
        return 1;
    }
    await DbInitializer.InitializeAsync(app.Services);
    using var scope = app.Services.CreateScope();
    var r = await scope.ServiceProvider.GetRequiredService<PlanMi.Infrastructure.Demo.DemoSeeder>().RunAsync();
    Console.WriteLine($"""

    Demo kliniği {(r.Replaced ? "sıfırlanıp yeniden kuruldu" : "kuruldu")}: {r.Appointments} randevu, {r.Patients} hasta.
      Tanıtım sayfası : {config["App:PublicWebUrl"] ?? "http://localhost:5173"}/klinik/{PlanMi.Infrastructure.Demo.DemoContent.Slug}
      Panel           : {config["App:PublicWebUrl"] ?? "http://localhost:5173"}/login
      Yönetici        : {PlanMi.Infrastructure.Demo.DemoContent.AdminEmail}
      Hekim           : {PlanMi.Infrastructure.Demo.DemoContent.DentistEmail}
      Sekreter        : {PlanMi.Infrastructure.Demo.DemoContent.ReceptionistEmail}
      Şifre (hepsi)   : {(demoPassword == PlanMi.Infrastructure.Demo.DemoContent.DevPassword ? demoPassword : "Demo__Password değeri")}
    """);
    return 0;
}

// KVKK gece işi elle: `dotnet run --project backend/src/PlanMi.Api -- kvkk-job [--dry-run]`. Kuru çalıştırma her ortamda (hiçbir şey
// değiştirmez); gerçek çalıştırma Development'ta veya Jobs__AllowManualKvkkRun=true ile (Azure'da Functions 03:00 çalıştırır; başka
// sağlayıcıda cron bu komutu çağırır). Sunucu başlatılmaz.
if (args.Contains("kvkk-job"))
{
    var dry = args.Contains("--dry-run");
    if (!dry && !app.Environment.IsDevelopment() && !config.GetValue("Jobs:AllowManualKvkkRun", false))
    {
        Console.Error.WriteLine("kvkk-job gerçek çalıştırma yalnızca Development'ta veya Jobs__AllowManualKvkkRun=true ile; burada yalnızca --dry-run. Hiçbir şey değiştirilmedi.");
        return 1;
    }
    await DbInitializer.InitializeAsync(app.Services);
    var run = await app.Services.GetRequiredService<PlanMi.Jobs.Privacy.KvkkJob>()
        .RunAsync(PlanMi.Domain.Enums.JobTrigger.Manual, dry, null, CancellationToken.None);
    Console.WriteLine($"KVKK işi ({(dry ? "kuru çalıştırma" : "çalıştırma")}): {run.CountsJson}; hata: {run.ErrorCount}{(run.Errors is null ? "" : " — " + run.Errors)}");
    return run.ErrorCount == 0 ? 0 : 2;
}

// Canlı ortam ayar denetimi (CORS/adres https, örnek JWT anahtarı, panelden KVKK çalıştırma kapalı): web sunucusu, veritabanına
// dokunmadan durur. CLI komutları (yukarıda) bu denetimden geçmez.
if (ProductionSettings.Applies(app.Environment.EnvironmentName) && ProductionSettings.Problems(config) is { Count: > 0 } problems)
{
    Console.Error.WriteLine("Canlı ortam ayarları eksik veya hatalı:\n - " + string.Join("\n - ", problems));
    return 1;
}

if (config.GetValue("Database:InitializeOnStartup", true))
    await DbInitializer.InitializeAsync(app.Services);

app.Run();
return 0;

public partial class Program; // entegrasyon testleri için
