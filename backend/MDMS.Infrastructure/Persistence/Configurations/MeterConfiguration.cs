using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MDMS.Infrastructure.Persistence.Configurations;

public sealed class MeterConfiguration : IEntityTypeConfiguration<Meter>
{
    public void Configure(EntityTypeBuilder<Meter> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.MeterNumber).HasMaxLength(100).IsRequired();
        builder.Property(x => x.LastReading).HasPrecision(18, 3).IsRequired();
        builder.Property(x => x.InstalledDate).IsRequired();
        builder.Property(x => x.Status).IsRequired();
        builder.Property(x => x.TariffCategory).IsRequired();
        builder.Property(x => x.DeactivatedReason).HasMaxLength(500);
        builder.Property(x => x.DeactivatedAt);
        builder.HasIndex(x => x.MeterNumber).IsUnique();
        builder.HasIndex(x => x.OwnerUserId);
        builder.HasIndex(x => x.ZoneId);
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.TariffCategory);
        builder.HasIndex(x => x.InstalledDate);
        builder.HasOne(x => x.OwnerUser).WithMany(x => x.OwnedMeters).HasForeignKey(x => x.OwnerUserId).OnDelete(DeleteBehavior.Restrict).IsRequired();
        builder.HasOne(x => x.Zone).WithMany(x => x.Meters).HasForeignKey(x => x.ZoneId).OnDelete(DeleteBehavior.Restrict).IsRequired();
    }
}
