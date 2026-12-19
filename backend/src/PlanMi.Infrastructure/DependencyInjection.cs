using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PlanMi.Application.Abstractions;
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

        services.AddOptions<EmailOptions>().Bind(config.GetSection("Email")).ValidateOnStart();
        services.AddSingleton<IValidateOptions<EmailOptions>, EmailOptionsValidator>();
        services.AddScoped<INotificationSender, SmtpEmailSender>();

        services.Configure<StorageOptions>(config.GetSection("Storage"));
        var storage = config["Storage:Provider"] ?? "LocalDisk";
        if (storage.Equals("AzureBlob", StringComparison.OrdinalIgnoreCase))
            services.AddSingleton<IFileStorage, AzureBlobFileStorage>();
        else
            services.AddSingleton<IFileStorage, LocalDiskFileStorage>();

        return services;
    }
}
