using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Common;
using PlanMi.Domain.Common;
using PlanMi.Domain.Entities;

namespace PlanMi.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant, IClock clock)
    : DbContext(options), IAppDbContext
{
    public DbSet<Clinic> Clinics => Set<Clinic>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Dentist> Dentists => Set<Dentist>();
    public DbSet<TreatmentType> TreatmentTypes => Set<TreatmentType>();
    public DbSet<DentistTreatmentType> DentistTreatmentTypes => Set<DentistTreatmentType>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<TreatmentTypeUnit> TreatmentTypeUnits => Set<TreatmentTypeUnit>();
    public DbSet<WorkingHour> WorkingHours => Set<WorkingHour>();
    public DbSet<BreakTime> BreakTimes => Set<BreakTime>();
    public DbSet<TimeOff> TimeOffs => Set<TimeOff>();
    public DbSet<ReservedBlock> ReservedBlocks => Set<ReservedBlock>();
    public DbSet<ClinicOpeningHour> ClinicOpeningHours => Set<ClinicOpeningHour>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<AppointmentStatusHistory> AppointmentStatusHistory => Set<AppointmentStatusHistory>();
    public DbSet<AppointmentNote> AppointmentNotes => Set<AppointmentNote>();
    public DbSet<ConsentRecord> ConsentRecords => Set<ConsentRecord>();
    public DbSet<EmailVerificationCode> EmailVerificationCodes => Set<EmailVerificationCode>();
    public DbSet<AppointmentAccessToken> AppointmentAccessTokens => Set<AppointmentAccessToken>();
    public DbSet<ConsentText> ConsentTexts => Set<ConsentText>();
    public DbSet<TreatmentSeries> TreatmentSeries => Set<TreatmentSeries>();
    public DbSet<TreatmentSeriesSession> TreatmentSeriesSessions => Set<TreatmentSeriesSession>();
    public DbSet<ClinicPage> ClinicPages => Set<ClinicPage>();
    public DbSet<ClinicPageSection> ClinicPageSections => Set<ClinicPageSection>();
    public DbSet<ClinicSocialLink> ClinicSocialLinks => Set<ClinicSocialLink>();
    public DbSet<GalleryImage> GalleryImages => Set<GalleryImage>();
    public DbSet<Faq> Faqs => Set<Faq>();
    public DbSet<AiContentDraft> AiContentDrafts => Set<AiContentDraft>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<EmailDailyUsage> EmailDailyUsages => Set<EmailDailyUsage>();
    public DbSet<SatisfactionSurvey> SatisfactionSurveys => Set<SatisfactionSurvey>();
    public DbSet<DataSubjectRequest> DataSubjectRequests => Set<DataSubjectRequest>();
    public DbSet<JobRun> JobRuns => Set<JobRun>();

    public Task<T> InBookingTransactionAsync<T>(Guid clinicId, Func<CancellationToken, Task<T>> action, CancellationToken ct) =>
        // Değeri değiştirmeyen UPDATE: satıra işlem sonuna kadar yazma kilidi alınır (sağlayıcıdan bağımsız düz SQL).
        InLockedTransactionAsync(System.Data.IsolationLevel.Serializable, token => Clinics.Where(c => c.Id == clinicId)
            .ExecuteUpdateAsync(u => u.SetProperty(c => c.SlotStepMinutes, c => c.SlotStepMinutes), token), action, ct);

    public Task<T> InSessionTransactionAsync<T>(Guid userId, Func<CancellationToken, Task<T>> action, CancellationToken ct) =>
        InLockedTransactionAsync(System.Data.IsolationLevel.ReadCommitted, token => Users.Where(x => x.Id == userId)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.SecurityStamp, x => x.SecurityStamp), token), action, ct);

    private Task<T> InLockedTransactionAsync<T>(System.Data.IsolationLevel isolation, Func<CancellationToken, Task> takeLock,
        Func<CancellationToken, Task<T>> action, CancellationToken ct)
    {
        var strategy = Database.CreateExecutionStrategy();
        var attempt = 0;
        return strategy.ExecuteAsync(async token =>
        {
            if (attempt++ > 0) ChangeTracker.Clear(); // önceki denemenin yarım kalan değişiklikleri atılır
            await using var tx = await Database.BeginTransactionAsync(isolation, token);
            await takeLock(token);
            var result = await action(token);
            await tx.CommitAsync(token);
            return result;
        }, ct);
    }

    /// <summary>
    /// Global query filter bu değeri kullanır. Klinik bağlamı yoksa Guid.Empty → hiçbir klinik verisi dönmez
    /// (güvenli varsayılan). EF, DbContext üyelerine referans veren filtreleri her sorguda parametreleştirir.
    /// </summary>
    public Guid CurrentClinicId => tenant.ClinicId ?? Guid.Empty;

    /// <summary>
    /// Yalnızca platform düzeyi işler (süper admin servisleri, zamanlanmış işler) için: yazma sırasında
    /// tenant korumasını kapatır. Okumada ayrıca IgnoreQueryFilters() gerekir.
    /// </summary>
    public bool TenantGuardDisabled { get; set; }

    public void DisableTenantGuard() => TenantGuardDisabled = true;

    public void ClearTracking() => ChangeTracker.Clear();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        // Tüm string'ler NVARCHAR (SQL Server varsayılanı Unicode). Uzunluklar entity konfigürasyonlarında.
        b.Properties<string>().AreUnicode();
        // DB'deki tüm DateTime değerleri UTC'dir; okunurken Kind=Utc işaretlenir.
        b.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        b.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        foreach (var et in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(IClinicScoped).IsAssignableFrom(et.ClrType) && et.BaseType is null && !et.IsOwned())
            {
                var method = typeof(AppDbContext).GetMethod(nameof(ApplyTenantFilter),
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                    .MakeGenericMethod(et.ClrType);
                method.Invoke(this, [modelBuilder]);
                modelBuilder.Entity(et.ClrType).HasIndex(nameof(IClinicScoped.ClinicId));
            }
        }
    }

    private void ApplyTenantFilter<T>(ModelBuilder modelBuilder) where T : class, IClinicScoped
    {
        Expression<Func<T, bool>> filter = e => e.ClinicId == CurrentClinicId;
        modelBuilder.Entity<T>().HasQueryFilter(filter);
    }

    public override Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        ApplyAuditAndTenantRules();
        return base.SaveChangesAsync(ct);
    }

    public override int SaveChanges()
    {
        ApplyAuditAndTenantRules();
        return base.SaveChanges();
    }

    private void ApplyAuditAndTenantRules()
    {
        var now = clock.UtcNow;
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State == EntityState.Added && entry.Entity is Entity e && e.CreatedAtUtc == default)
                e.CreatedAtUtc = now;

            if (entry.Entity is not IClinicScoped scoped || TenantGuardDisabled) continue;
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;

            if (entry.State == EntityState.Added && scoped.ClinicId == Guid.Empty && tenant.ClinicId is { } cid)
                scoped.ClinicId = cid;

            // Başka kliniğe veri yazma girişimi: kod hatası veya saldırı — asla izin verilmez.
            if (tenant.ClinicId is null || scoped.ClinicId != tenant.ClinicId)
                throw new ForbiddenAppException("tenant.crossClinicWrite", $"Cross-clinic write blocked for {entry.Entity.GetType().Name}");
        }
    }

    private sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private sealed class NullableUtcDateTimeConverter() : ValueConverter<DateTime?, DateTime?>(
        v => v.HasValue ? (v.Value.Kind == DateTimeKind.Utc ? v : v.Value.ToUniversalTime()) : v,
        v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);
}
