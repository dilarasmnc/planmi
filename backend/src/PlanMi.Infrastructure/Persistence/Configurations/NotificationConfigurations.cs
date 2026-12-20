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
