using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PlanMi.Application.Admin;
using PlanMi.Application.Auth;
using PlanMi.Application.Common;
using PlanMi.Application.Staff;
using PlanMi.Domain.Entities;

namespace PlanMi.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<AppOptions>(config.GetSection("App"));
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>(); // PBKDF2 (ASP.NET Identity)
        services.AddScoped<PasswordResetService>();
        services.AddScoped<AuthService>();
        services.AddScoped<SuperAdminService>();
        services.AddScoped<StaffService>();
        return services;
    }
}
