using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PlanMi.Application.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Infrastructure.Persistence;

public static class DbInitializer
{
    /// <summary>
    /// Migration'ları uygular (Database__MigrateOnStartup=true ise) ve hiç süper admin yoksa
    /// Seed__SuperAdmin* ortam değişkenlerinden ilk süper admini oluşturur.
    /// </summary>
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var config = sp.GetRequiredService<IConfiguration>();
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("DbInitializer");
        var db = sp.GetRequiredService<AppDbContext>();

        if (config.GetValue("Database:MigrateOnStartup", true))
        {
            log.LogInformation("Applying database migrations...");
            await db.Database.MigrateAsync(ct);
        }

        if (await db.Users.AnyAsync(u => u.Role == UserRole.SuperAdmin, ct)) return;

        var email = config["Seed:SuperAdminEmail"];
        var password = config["Seed:SuperAdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            log.LogWarning("No super admin exists and Seed__SuperAdminEmail/Password are not set.");
            return;
        }
        Security.EnsurePasswordPolicy(password);
        var hasher = sp.GetRequiredService<IPasswordHasher<User>>();
        var user = new User
        {
            Email = email.Trim(),
            NormalizedEmail = Security.NormalizeEmail(email),
            FullName = config["Seed:SuperAdminName"] ?? "PlanMi Admin",
            Role = UserRole.SuperAdmin,
        };
        user.PasswordHash = hasher.HashPassword(user, password);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        log.LogInformation("Initial super admin created: {Email}", user.Email);
    }
}
