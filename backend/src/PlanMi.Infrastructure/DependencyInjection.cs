using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PlanMi.Application.Abstractions;
using Microsoft.Extensions.Logging;
using PlanMi.Application.Ai;
using PlanMi.Infrastructure.Ai;
using PlanMi.Infrastructure.Auditing;
using PlanMi.Infrastructure.Notifications;
using PlanMi.Infrastructure.Persistence;
using PlanMi.Infrastructure.Storage;

namespace PlanMi.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Altyapı servislerini kaydeder. Sağlayıcı seçimi yalnızca yapılandırmayla yapılır
    /// (Storage__Provider, Email__Provider); kodda Azure'a özel sabit yoktur.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var cs = config.GetConnectionString("Default")
                 ?? throw new InvalidOperationException("ConnectionStrings__Default ayarlanmamış.");
        services.AddDbContext<AppDbContext>(o => o.UseSqlServer(cs, sql => sql.EnableRetryOnFailure(3)));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<IAuditLogger, AuditLogger>();
        services.AddScoped<Demo.DemoSeeder>();

        services.AddOptions<EmailOptions>().Bind(config.GetSection("Email")).ValidateOnStart();
        services.AddSingleton<IValidateOptions<EmailOptions>, EmailOptionsValidator>();
        services.AddScoped<INotificationSender, SmtpEmailSender>();
        services.AddSingleton<Application.Notifications.IEmailUsage, EmailUsage>();

        AddAi(services, config);

        services.Configure<StorageOptions>(config.GetSection("Storage"));
        var storage = config["Storage:Provider"] ?? "LocalDisk";
        if (storage.Equals("AzureBlob", StringComparison.OrdinalIgnoreCase))
            services.AddSingleton<IFileStorage, AzureBlobFileStorage>();
        else
            services.AddSingleton<IFileStorage, LocalDiskFileStorage>();

        return services;
    }

    /// <summary>
    /// AI sağlayıcısı yalnızca `Ai__Provider` ile seçilir (None/Fake/Groq/Gemini); Groq seçiliyken Gemini anahtarı da varsa
    /// Groq hatasında otomatik Gemini. Anahtar eksikse veya Fake canlıda seçildiyse uygulama başlamaz.
    /// </summary>
    private static void AddAi(IServiceCollection services, IConfiguration config)
    {
        services.AddOptions<AiOptions>().Bind(config.GetSection("Ai")).PostConfigure(o => o.ApplyDefaults()).ValidateOnStart();
        services.AddSingleton<IValidateOptions<AiOptions>, AiOptionsValidator>();
        services.AddHttpClient("ai.groq");
        services.AddHttpClient("ai.gemini");
        services.AddScoped<IAiProvider>(sp =>
        {
            var o = sp.GetRequiredService<IOptions<AiOptions>>().Value;
            var http = sp.GetRequiredService<IHttpClientFactory>();
            HttpClient Client(string name) { var c = http.CreateClient(name); c.Timeout = TimeSpan.FromSeconds(o.TimeoutSeconds); return c; }
            var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("PlanMi.Ai");
            IAiProvider? gemini = string.IsNullOrWhiteSpace(o.Gemini.ApiKey) ? null : new GeminiAiProvider(Client("ai.gemini"), o.Gemini, log);
            return o.Provider.ToLowerInvariant() switch
            {
                "fake" => new FakeAiProvider(),
                "groq" => gemini is null
                    ? new GroqAiProvider(Client("ai.groq"), o.Groq, log)
                    : new FallbackAiProvider(new GroqAiProvider(Client("ai.groq"), o.Groq, log), gemini, sp.GetRequiredService<ILogger<FallbackAiProvider>>()),
                "gemini" => gemini!,
                _ => new DisabledAiProvider(),
            };
        });
    }
}
