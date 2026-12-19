using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlanMi.Domain.Entities;

namespace PlanMi.Infrastructure.Persistence.Configurations;

public class PatientConfiguration : IEntityTypeConfiguration<Patient>
{
    public void Configure(EntityTypeBuilder<Patient> b)
    {
        b.Property(x => x.FullName).HasMaxLength(200).IsRequired();
        b.Property(x => x.Phone).HasMaxLength(32);
        b.Property(x => x.Email).HasMaxLength(256);
        b.Property(x => x.NormalizedEmail).HasMaxLength(256);
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ClinicId, x.NormalizedEmail });
        b.HasIndex(x => new { x.ClinicId, x.Phone });
    }
}

public class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> b)
    {
        b.Property(x => x.ComplaintText).HasMaxLength(2000);
        b.Property(x => x.CancelReason).HasMaxLength(500);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Dentist).WithMany().HasForeignKey(x => x.DentistId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Unit).WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.TreatmentType).WithMany().HasForeignKey(x => x.TreatmentTypeId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.History).WithOne().HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Notes).WithOne().HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Cascade);
        // Çakışma sorguları bu indeksleri kullanır (serializable işlemde aralık kilidi buradan alınır).
        b.HasIndex(x => new { x.DentistId, x.StartUtc, x.EndUtc });
        b.HasIndex(x => new { x.UnitId, x.StartUtc, x.EndUtc });
        b.HasIndex(x => new { x.ClinicId, x.StartUtc });
        b.HasIndex(x => x.PatientId);
    }
}

public class AppointmentStatusHistoryConfiguration : IEntityTypeConfiguration<AppointmentStatusHistory>
{
    public void Configure(EntityTypeBuilder<AppointmentStatusHistory> b)
    {
        b.Property(x => x.Reason).HasMaxLength(500);
        b.HasIndex(x => x.AppointmentId);
    }
}

public class AppointmentNoteConfiguration : IEntityTypeConfiguration<AppointmentNote>
{
    public void Configure(EntityTypeBuilder<AppointmentNote> b)
    {
        b.Property(x => x.Body).HasMaxLength(2000).IsRequired();
        b.HasOne<User>().WithMany().HasForeignKey(x => x.AuthorUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.AppointmentId);
    }
}

public class ConsentRecordConfiguration : IEntityTypeConfiguration<ConsentRecord>
{
    public void Configure(EntityTypeBuilder<ConsentRecord> b)
    {
        b.Property(x => x.IpAddress).HasMaxLength(64);
        b.HasOne<ConsentText>().WithMany().HasForeignKey(x => x.ConsentTextId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Appointment>().WithMany().HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.RecordedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.PatientId);
        b.HasIndex(x => new { x.AppointmentId, x.Kind });
    }
}

public class EmailVerificationCodeConfiguration : IEntityTypeConfiguration<EmailVerificationCode>
{
    public void Configure(EntityTypeBuilder<EmailVerificationCode> b)
    {
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.NormalizedEmail).HasMaxLength(320).IsRequired();
        b.Property(x => x.CodeHash).HasMaxLength(128).IsRequired();
        b.Property(x => x.IpAddress).HasMaxLength(64);
        // E-posta başına saatlik sayım tüm klinikler genelinde yapılır (e-posta kotası korunur).
        b.HasIndex(x => new { x.NormalizedEmail, x.CreatedAtUtc });
    }
}

public class AppointmentAccessTokenConfiguration : IEntityTypeConfiguration<AppointmentAccessToken>
{
    public void Configure(EntityTypeBuilder<AppointmentAccessToken> b)
    {
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Appointment>().WithMany().HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.AppointmentId);
    }
}

public class ConsentTextConfiguration : IEntityTypeConfiguration<ConsentText>
{
    public void Configure(EntityTypeBuilder<ConsentText> b)
    {
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.PublishedByUserId).OnDelete(DeleteBehavior.Restrict);
        // Uzun hukuki metin: 4000'i aşan uzunluk SQL Server'da nvarchar(max) olur; sınır servis katmanında.
        b.OwnsLocalized(x => x.Body, "Body", PlanMi.Application.Consent.ConsentTemplates.MaxBodyLength);
        b.Property(x => x.TemplateVersion).HasMaxLength(20);
        b.HasIndex(x => new { x.ClinicId, x.Kind, x.Version }).IsUnique();
    }
}

public class TreatmentSeriesConfiguration : IEntityTypeConfiguration<TreatmentSeries>
{
    public void Configure(EntityTypeBuilder<TreatmentSeries> b)
    {
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.TreatmentType).WithMany().HasForeignKey(x => x.TreatmentTypeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Dentist>().WithMany().HasForeignKey(x => x.DentistId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Sessions).WithOne(x => x.Series).HasForeignKey(x => x.SeriesId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => x.PatientId);
    }
}

public class TreatmentSeriesSessionConfiguration : IEntityTypeConfiguration<TreatmentSeriesSession>
{
    public void Configure(EntityTypeBuilder<TreatmentSeriesSession> b)
    {
        // Bir randevu en fazla bir seansa bağlanır (bire bir; EF benzersiz indeksi NULL'ları hariç tutar).
        b.HasOne(x => x.Appointment).WithOne(a => a.SeriesSession)
            .HasForeignKey<TreatmentSeriesSession>(x => x.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.SeriesId, x.SessionNo }).IsUnique();
        b.HasIndex(x => x.PlannedDate);
    }
}
