using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Notifications;
using PlanMi.Jobs.Notifications;

namespace PlanMi.Jobs;

public static class DependencyInjection
{
    /// <summary>
    /// Zamanlanmış işler (tetikleyiciden bağımsız): Azure Functions zamanlayıcısı, geliştirmede API içi çalıştırıcı ve
    /// API'nin "anında gönder" yolu aynı sınıfları kullanır.
    /// </summary>
    public static IServiceCollection AddJobs(this IServiceCollection services)
    {
        services.AddSingleton<NotificationDispatcher>();
        services.AddSingleton<INotificationDispatcher>(sp => sp.GetRequiredService<NotificationDispatcher>());
        services.AddSingleton<NotificationScheduler>();
        services.AddSingleton<NotificationJob>();
        services.AddSingleton<Privacy.KvkkJob>();
        // HTTP isteği olmayan sunucu (Functions): kullanıcı/klinik bağlamı yok. API kendi HttpTenantContext'ini zaten kaydeder.
        services.TryAddScoped<ITenantContext, NoTenantContext>();
        return services;
    }
}

/// <summary>Zamanlanmış işler için boş tenant bağlamı: işler tenant filtresi yerine açık klinik koşullarıyla sorgular.</summary>
public sealed class NoTenantContext : ITenantContext
{
    public Guid? UserId => null;
    public Domain.Enums.UserRole? Role => null;
    public Guid? ClinicId => null;
    public bool IsSuperAdminViewSession => false;
    public bool IsEditMode => false;
    public string? IpAddress => null;
}
