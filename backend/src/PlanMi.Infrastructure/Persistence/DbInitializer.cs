using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PlanMi.Application.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Infrastructure.Persistence;

public static class DbInitializer
{
    /// <summary>
    /// Migration'ları uygular (Database__MigrateOnStartup=true ise) ve hiç süper admin yoksa ilk süper
    /// admini oluşturur. Kurallar için <see cref="SuperAdminSeedPolicy"/>.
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

        var env = sp.GetRequiredService<IHostEnvironment>();
        if (await db.Users.AnyAsync(u => u.Role == UserRole.SuperAdmin, ct))
        {
            if (!env.IsDevelopment() && !string.IsNullOrEmpty(config["Seed:SuperAdminPassword"]))
                log.LogWarning("A super admin already exists; remove Seed__SuperAdminPassword from this environment's settings.");
            return;
        }

        var seed = SuperAdminSeedPolicy.Resolve(env.IsDevelopment(),
            config["Seed:SuperAdminEmail"], config["Seed:SuperAdminPassword"], config["Seed:SuperAdminName"]);
        var hasher = sp.GetRequiredService<IPasswordHasher<User>>();
        var user = new User
        {
            Email = seed.Email,
            NormalizedEmail = Security.NormalizeEmail(seed.Email),
            FullName = seed.Name,
            Role = UserRole.SuperAdmin,
        };
        user.PasswordHash = hasher.HashPassword(user, seed.Password);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        log.LogInformation("Initial super admin created: {Email}", user.Email);
    }
}
