using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MDMS.Infrastructure.Persistence.Configurations;

public sealed class ZoneSettingsConfiguration : IEntityTypeConfiguration<ZoneSettings>
{
    public void Configure(EntityTypeBuilder<ZoneSettings> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Key).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Value).HasMaxLength(4000).IsRequired();
        builder.HasIndex(x => x.ZoneId);
        builder.HasIndex(x => new { x.ZoneId, x.Key }).IsUnique();
        builder.HasOne(x => x.Zone).WithMany(x => x.Settings).HasForeignKey(x => x.ZoneId).OnDelete(DeleteBehavior.Restrict).IsRequired();
    }
}
