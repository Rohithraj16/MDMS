using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MDMS.Infrastructure.Persistence.Configurations;

public sealed class ZoneConfiguration : IEntityTypeConfiguration<Zone>
{
    public void Configure(EntityTypeBuilder<Zone> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Location).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Pincode).HasMaxLength(16).IsRequired();
        builder.Property(x => x.Latitude).HasPrecision(9, 6);
        builder.Property(x => x.Longitude).HasPrecision(9, 6);
        builder.Property(x => x.Description).HasMaxLength(2000);
        builder.Property(x => x.Status).IsRequired();
        builder.HasIndex(x => x.AdminUserId);
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.Pincode);
        builder.HasOne(x => x.AdminUser)
            .WithMany(x => x.AdministeredZones)
            .HasForeignKey(x => x.AdminUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);
    }
}
