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

        await EnsureConsentTextsAsync(db, log, ct);
        await UpgradeConsentTemplatesAsync(db, log, ct);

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
        log.LogInformation("Initial super admin created (user {UserId}).", user.Id); // e-posta log'a yazılmaz
    }

    /// <summary>
    /// KVKK metni olmayan kliniklere şablondan ilk sürümü ekler (3.3 öncesi açılmış klinikler). Yeni klinikler bunu
    /// oluşturulurken alır. Platform bağlamında yazıldığı için tenant koruması bilinçli olarak kapatılır. İdempotent.
    /// </summary>
    private static async Task EnsureConsentTextsAsync(AppDbContext db, ILogger log, CancellationToken ct)
    {
        var missing = await db.Clinics.AsNoTracking()
            .Where(c => !db.ConsentTexts.IgnoreQueryFilters().Any(t => t.ClinicId == c.Id))
            .Select(c => c.Id).ToListAsync(ct);
        if (missing.Count == 0) return;
        db.DisableTenantGuard();
        foreach (var id in missing) db.ConsentTexts.AddRange(PlanMi.Application.Consent.ConsentTextService.DefaultsFor(id));
        await db.SaveChangesAsync(ct);
        log.LogInformation("KVKK template texts added to {Count} clinic(s).", missing.Count);
    }

    /// <summary>
    /// Devora şablonu yeni sürüme geçtiğinde (ConsentTemplates.TemplateVersion), yürürlükteki metni hiç düzenlenmemiş
    /// (eski şablonun aynısı) klinikler için yeni şablondan yeni sürüm yayınlar. Klinik metni düzenlediyse dokunulmaz.
    /// Eski sürümler değişmez; önceki onaylar kendi sürümlerine bağlı kalır. Her yükseltme audit'e yazılır. İdempotent.
    /// </summary>
    public static async Task UpgradeConsentTemplatesAsync(AppDbContext db, ILogger log, CancellationToken ct)
    {
        var current = PlanMi.Application.Consent.ConsentTemplates.TemplateVersion;
        var latest = await db.ConsentTexts.IgnoreQueryFilters().AsNoTracking()
            .GroupBy(t => new { t.ClinicId, t.Kind })
            .Select(g => g.OrderByDescending(t => t.Version).First())
            .ToListAsync(ct);
        var stale = latest.Where(t => t.TemplateVersion is not null && t.TemplateVersion != current).ToList();
        if (stale.Count == 0) return;
        db.DisableTenantGuard();
        foreach (var t in stale)
        {
            var next = new ConsentText
            {
                ClinicId = t.ClinicId, Kind = t.Kind, Version = t.Version + 1,
                Body = PlanMi.Application.Consent.ConsentTemplates.For(t.Kind), TemplateVersion = current,
            };
            db.ConsentTexts.Add(next);
            db.AuditLogs.Add(new AuditLog
            {
                ClinicId = t.ClinicId, Action = "consentText.templateUpgrade", EntityType = nameof(ConsentText), EntityId = next.Id.ToString(),
                Details = System.Text.Json.JsonSerializer.Serialize(new { kind = t.Kind.ToString(), version = next.Version, from = t.TemplateVersion, to = current }),
            });
        }
        // Yöneticiye panelde "KVKK şablonunuz güncellendi, lütfen inceleyin" uyarısı (kapatana kadar).
        var clinicIds = stale.Select(t => t.ClinicId).Distinct().ToList();
        var now = DateTime.UtcNow;
        await foreach (var c in db.Clinics.Where(c => clinicIds.Contains(c.Id)).AsAsyncEnumerable().WithCancellation(ct))
        {
            c.ConsentTemplateUpgradedTo = current;
            c.ConsentTemplateUpgradedAtUtc = now;
        }
        await db.SaveChangesAsync(ct);
        log.LogInformation("KVKK template upgraded to {Version} for {Count} text(s).", current, stale.Count);
    }
}
