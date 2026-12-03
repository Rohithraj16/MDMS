using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MDMS.Infrastructure.Persistence.Configurations;

public sealed class MeterReadingConfiguration : IEntityTypeConfiguration<MeterReading>
{
    public void Configure(EntityTypeBuilder<MeterReading> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Value).HasPrecision(18, 3).IsRequired();
        builder.Property(x => x.Timestamp).IsRequired();
        builder.Property(x => x.Source).IsRequired();
        builder.HasIndex(x => x.MeterId);
        builder.HasIndex(x => new { x.MeterId, x.Timestamp });
        builder.HasIndex(x => x.Source);
        builder.HasOne(x => x.Meter).WithMany(x => x.Readings).HasForeignKey(x => x.MeterId).OnDelete(DeleteBehavior.Restrict).IsRequired();
    }
}
