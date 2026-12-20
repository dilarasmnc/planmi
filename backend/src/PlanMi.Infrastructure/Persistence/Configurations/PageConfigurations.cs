using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlanMi.Domain.Entities;

namespace PlanMi.Infrastructure.Persistence.Configurations;

public class ClinicPageConfiguration : IEntityTypeConfiguration<ClinicPage>
{
    public void Configure(EntityTypeBuilder<ClinicPage> b)
    {
        b.HasIndex(x => x.ClinicId).IsUnique();
        b.OwnsLocalized(x => x.Tagline, "Tagline", 160);
        b.OwnsLocalized(x => x.About, "About", 4000);
        b.OwnsLocalized(x => x.SeoTitle, "SeoTitle", 70);
        b.OwnsLocalized(x => x.SeoDescription, "SeoDescription", 160);
        b.Property(x => x.LogoUrl).HasMaxLength(1000);
        b.Property(x => x.LogoPath).HasMaxLength(400);
        b.Property(x => x.CoverUrl).HasMaxLength(1000);
        b.Property(x => x.CoverPath).HasMaxLength(400);
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class ClinicPageSectionConfiguration : IEntityTypeConfiguration<ClinicPageSection>
{
    public void Configure(EntityTypeBuilder<ClinicPageSection> b)
    {
        b.HasIndex(x => new { x.ClinicId, x.Key }).IsUnique();
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class ClinicSocialLinkConfiguration : IEntityTypeConfiguration<ClinicSocialLink>
{
    public void Configure(EntityTypeBuilder<ClinicSocialLink> b)
    {
        b.Property(x => x.Url).HasMaxLength(300).IsRequired();
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class GalleryImageConfiguration : IEntityTypeConfiguration<GalleryImage>
{
    public void Configure(EntityTypeBuilder<GalleryImage> b)
    {
        b.Property(x => x.Url).HasMaxLength(1000).IsRequired();
        b.Property(x => x.StoragePath).HasMaxLength(400).IsRequired();
        b.OwnsLocalized(x => x.Caption, "Caption", 200);
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class FaqConfiguration : IEntityTypeConfiguration<Faq>
{
    public void Configure(EntityTypeBuilder<Faq> b)
    {
        b.OwnsLocalized(x => x.Question, "Question", 300);
        b.OwnsLocalized(x => x.Answer, "Answer", 2000);
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class AiContentDraftConfiguration : IEntityTypeConfiguration<AiContentDraft>
{
    public void Configure(EntityTypeBuilder<AiContentDraft> b)
    {
        b.Property(x => x.Question).HasMaxLength(300);
        b.Property(x => x.Text).HasMaxLength(4000);
        b.Property(x => x.Provider).HasMaxLength(40);
        b.HasIndex(x => new { x.ClinicId, x.Target, x.CreatedAtUtc });
        b.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
    }
}
