using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MDMS.Infrastructure.Persistence.Configurations;

public sealed class AlertConfiguration : IEntityTypeConfiguration<Alert>
{
    public void Configure(EntityTypeBuilder<Alert> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Severity).IsRequired();
        builder.Property(x => x.Type).IsRequired();
        builder.Property(x => x.Status).IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.Details).HasMaxLength(2000);
        builder.Property(x => x.ActiveRuleKey).HasMaxLength(100);
        builder.Property(x => x.Note).HasMaxLength(2000);
        builder.HasIndex(x => x.ZoneId);
        builder.HasIndex(x => x.MeterId);
        builder.HasIndex(x => x.Severity);
        builder.HasIndex(x => x.Type);
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.CreatedAt);
        builder.HasIndex(x => new { x.ZoneId, x.CreatedAt });
        builder.HasIndex(x => x.ActiveRuleKey).IsUnique().HasFilter("\"ActiveRuleKey\" IS NOT NULL AND \"Status\" = 0");
        builder.HasOne(x => x.Zone).WithMany(x => x.Alerts).HasForeignKey(x => x.ZoneId).OnDelete(DeleteBehavior.Restrict).IsRequired();
        builder.HasOne(x => x.Meter).WithMany(x => x.Alerts).HasForeignKey(x => x.MeterId).OnDelete(DeleteBehavior.Restrict).IsRequired();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.LastChangedByUserId).OnDelete(DeleteBehavior.SetNull);
    }
}
