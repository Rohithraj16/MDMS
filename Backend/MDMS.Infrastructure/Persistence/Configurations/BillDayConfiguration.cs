using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MDMS.Infrastructure.Persistence.Configurations;

public sealed class BillDayConfiguration : IEntityTypeConfiguration<BillDay>
{
    public void Configure(EntityTypeBuilder<BillDay> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Date).IsRequired();
        builder.Property(x => x.Reading).HasPrecision(18, 3).IsRequired();
        builder.Property(x => x.Consumption).HasPrecision(18, 3).IsRequired();
        builder.Property(x => x.Cost).HasPrecision(18, 2).IsRequired();
        builder.HasIndex(x => x.BillId);
        builder.HasIndex(x => new { x.BillId, x.Date });
        builder.HasIndex(x => x.Date);
        builder.HasOne(x => x.Bill).WithMany(x => x.Days).HasForeignKey(x => x.BillId).OnDelete(DeleteBehavior.Restrict).IsRequired();
    }
}
