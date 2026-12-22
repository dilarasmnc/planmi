using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlanMi.Domain.Entities;

namespace PlanMi.Infrastructure.Persistence.Configurations;

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.Property(x => x.DedupKey).HasMaxLength(120).IsRequired();
        b.HasIndex(x => x.DedupKey).IsUnique(); // aynı olay/hatırlatma iki kez kuyruğa girmez
        b.Property(x => x.Recipient).HasMaxLength(256).IsRequired();
        b.Property(x => x.LastError).HasMaxLength(80);
        b.HasIndex(x => new { x.Status, x.DueAtUtc }); // gönderici: bekleyenler
        b.HasIndex(x => new { x.ClinicId, x.AppointmentId });
        b.HasIndex(x => new { x.ClinicId, x.PatientId }); // anonimleştirme
        b.HasIndex(x => x.DataRequestId);
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class EmailDailyUsageConfiguration : IEntityTypeConfiguration<EmailDailyUsage>
{
    public void Configure(EntityTypeBuilder<EmailDailyUsage> b)
    {
        b.HasKey(x => x.DateUtc);
    }
}

public class SatisfactionSurveyConfiguration : IEntityTypeConfiguration<SatisfactionSurvey>
{
    public void Configure(EntityTypeBuilder<SatisfactionSurvey> b)
    {
        b.HasIndex(x => x.AppointmentId).IsUnique(); // randevu başına tek yanıt (eşzamanlı ikinci gönderim de reddedilir)
        b.HasIndex(x => new { x.ClinicId, x.CreatedAtUtc });
        b.Property(x => x.Comment).HasMaxLength(SatisfactionSurveyRules.MaxCommentLength);
        b.ToTable(t => t.HasCheckConstraint("CK_SatisfactionSurveys_Score", "[Score] BETWEEN 1 AND 5"));
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Appointment>().WithMany().HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Dentist>().WithMany().HasForeignKey(x => x.DentistId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class DataSubjectRequestConfiguration : IEntityTypeConfiguration<DataSubjectRequest>
{
    public void Configure(EntityTypeBuilder<DataSubjectRequest> b)
    {
        b.Property(x => x.RejectionReason).HasMaxLength(1000);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasIndex(x => new { x.ClinicId, x.Status, x.CreatedAtUtc });
        b.HasIndex(x => x.PatientId);
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class JobRunConfiguration : IEntityTypeConfiguration<JobRun>
{
    public void Configure(EntityTypeBuilder<JobRun> b)
    {
        b.Property(x => x.Job).HasMaxLength(40).IsRequired();
        b.Property(x => x.CountsJson).HasMaxLength(4000).IsRequired();
        b.Property(x => x.Errors).HasMaxLength(2000);
        b.HasIndex(x => new { x.Job, x.CreatedAtUtc });
    }
}
