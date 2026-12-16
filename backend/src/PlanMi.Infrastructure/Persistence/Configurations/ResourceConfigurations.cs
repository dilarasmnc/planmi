using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlanMi.Domain.Common;
using PlanMi.Domain.Entities;

namespace PlanMi.Infrastructure.Persistence.Configurations;

internal static class LocalizedTextMapping
{
    /// <summary>LocalizedText → "{Ad}_Tr" ve "{Ad}_En" NVARCHAR sütunları (JSON yok; taşınabilir).</summary>
    public static void OwnsLocalized<T>(this EntityTypeBuilder<T> b, Expression<Func<T, LocalizedText?>> nav, string name, int? maxLength)
        where T : class
    {
        b.OwnsOne(nav!, o =>
        {
            var tr = o.Property(x => x.Tr).HasColumnName($"{name}_Tr");
            var en = o.Property(x => x.En).HasColumnName($"{name}_En");
            if (maxLength is { } m) { tr.HasMaxLength(m); en.HasMaxLength(m); }
        });
        b.Navigation(nav!).IsRequired();
    }
}

public class DentistConfiguration : IEntityTypeConfiguration<Dentist>
{
    public void Configure(EntityTypeBuilder<Dentist> b)
    {
        b.Property(x => x.FullName).HasMaxLength(200).IsRequired();
        b.Property(x => x.Title).HasMaxLength(50);
        b.Property(x => x.PhotoUrl).HasMaxLength(1000);
        b.OwnsLocalized(x => x.Specialty, "Specialty", 200);
        b.OwnsLocalized(x => x.Education, "Education", 1000);
        b.OwnsLocalized(x => x.Bio, "Bio", 4000);
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.UserId).IsUnique(); // EF, nullable sütunda "IS NOT NULL" filtresi ekler: girişsiz birden çok hekim olabilir
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.TreatmentTypes).WithOne().HasForeignKey(x => x.DentistId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.WorkingHours).WithOne().HasForeignKey(x => x.DentistId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Breaks).WithOne().HasForeignKey(x => x.DentistId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class TreatmentTypeConfiguration : IEntityTypeConfiguration<TreatmentType>
{
    public void Configure(EntityTypeBuilder<TreatmentType> b)
    {
        b.OwnsLocalized(x => x.Name, "Name", 150);
        b.OwnsLocalized(x => x.Description, "Description", 4000);
        b.Property(x => x.Price).HasPrecision(12, 2);
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.AllowedUnits).WithOne().HasForeignKey(x => x.TreatmentTypeId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class DentistTreatmentTypeConfiguration : IEntityTypeConfiguration<DentistTreatmentType>
{
    public void Configure(EntityTypeBuilder<DentistTreatmentType> b)
    {
        b.HasKey(x => new { x.DentistId, x.TreatmentTypeId });
        b.HasOne(x => x.TreatmentType).WithMany().HasForeignKey(x => x.TreatmentTypeId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class UnitConfiguration : IEntityTypeConfiguration<Unit>
{
    public void Configure(EntityTypeBuilder<Unit> b)
    {
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class TreatmentTypeUnitConfiguration : IEntityTypeConfiguration<TreatmentTypeUnit>
{
    public void Configure(EntityTypeBuilder<TreatmentTypeUnit> b)
    {
        b.HasKey(x => new { x.TreatmentTypeId, x.UnitId });
        b.HasOne<Unit>().WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class WorkingHourConfiguration : IEntityTypeConfiguration<WorkingHour>
{
    public void Configure(EntityTypeBuilder<WorkingHour> b) => b.HasIndex(x => new { x.DentistId, x.DayOfWeek });
}

public class BreakTimeConfiguration : IEntityTypeConfiguration<BreakTime>
{
    public void Configure(EntityTypeBuilder<BreakTime> b) => b.HasIndex(x => new { x.DentistId, x.DayOfWeek });
}

public class TimeOffConfiguration : IEntityTypeConfiguration<TimeOff>
{
    public void Configure(EntityTypeBuilder<TimeOff> b)
    {
        b.Property(x => x.Reason).HasMaxLength(500);
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Dentist>().WithMany().HasForeignKey(x => x.DentistId).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.ClinicId, x.StartUtc, x.EndUtc });
    }
}

public class ReservedBlockConfiguration : IEntityTypeConfiguration<ReservedBlock>
{
    public void Configure(EntityTypeBuilder<ReservedBlock> b)
    {
        b.Property(x => x.Note).HasMaxLength(500);
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Dentist>().WithMany().HasForeignKey(x => x.DentistId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Unit>().WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.DentistId, x.StartUtc });
    }
}

public class ClinicOpeningHourConfiguration : IEntityTypeConfiguration<ClinicOpeningHour>
{
    public void Configure(EntityTypeBuilder<ClinicOpeningHour> b)
    {
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.ClinicId, x.DayOfWeek }).IsUnique();
    }
}
