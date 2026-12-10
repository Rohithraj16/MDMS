using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MDMS.Infrastructure.Persistence.Configurations;

public sealed class BillGenerationRunConfiguration : IEntityTypeConfiguration<BillGenerationRun>
{
    public void Configure(EntityTypeBuilder<BillGenerationRun> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.BillingMonth).IsRequired();
        builder.Property(x => x.EligibleCount).IsRequired();
        builder.Property(x => x.GeneratedCount).IsRequired();
        builder.Property(x => x.ExistingCount).IsRequired();
        builder.Property(x => x.SkippedCount).IsRequired();
        builder.Property(x => x.SkippedMetersJson);
        builder.Property(x => x.GeneratedAt).IsRequired();

        builder.HasIndex(x => x.BillingMonth);
        builder.HasIndex(x => x.GeneratedAt);
        builder.HasIndex(x => x.TriggeredByUserId);

        builder.HasOne(x => x.TriggeredByUser)
            .WithMany()
            .HasForeignKey(x => x.TriggeredByUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);
    }
}
