using Microsoft.EntityFrameworkCore;
using PlanMi.Domain.Entities;

namespace PlanMi.Application.Abstractions;

public interface IAppDbContext
{
    DbSet<Clinic> Clinics { get; }
    DbSet<User> Users { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<PasswordResetToken> PasswordResetTokens { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<Dentist> Dentists { get; }
    DbSet<TreatmentType> TreatmentTypes { get; }
    DbSet<DentistTreatmentType> DentistTreatmentTypes { get; }
    DbSet<Unit> Units { get; }
    DbSet<TreatmentTypeUnit> TreatmentTypeUnits { get; }
    DbSet<WorkingHour> WorkingHours { get; }
    DbSet<BreakTime> BreakTimes { get; }
    DbSet<TimeOff> TimeOffs { get; }
    DbSet<ReservedBlock> ReservedBlocks { get; }
    DbSet<ClinicOpeningHour> ClinicOpeningHours { get; }

    /// <summary>Yalnızca platform işleri (süper admin klinik kurulumu, zamanlanmış işler) için tenant yazma korumasını kapatır.</summary>
    void DisableTenantGuard();

    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
