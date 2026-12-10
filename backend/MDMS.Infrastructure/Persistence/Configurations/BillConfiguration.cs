using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MDMS.Infrastructure.Persistence.Configurations;

public sealed class BillConfiguration : IEntityTypeConfiguration<Bill>
{
    public void Configure(EntityTypeBuilder<Bill> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.BillingMonth).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.EnergyCharge).HasPrecision(18, 2).HasDefaultValue(0m).IsRequired();
        builder.Property(x => x.FixedCharge).HasPrecision(18, 2).HasDefaultValue(0m).IsRequired();
        builder.Property(x => x.Tax).HasPrecision(18, 2).HasDefaultValue(0m).IsRequired();
        builder.Property(x => x.LateFee).HasPrecision(18, 2).HasDefaultValue(0m).IsRequired();
        builder.Property(x => x.DueDate).IsRequired();
        builder.Property(x => x.GeneratedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").IsRequired();
        builder.Property(x => x.DueReminderSentAt);
        builder.Property(x => x.Status).IsRequired();
        builder.HasIndex(x => x.CustomerId);
        builder.HasIndex(x => new { x.CustomerId, x.BillingMonth });
        builder.HasIndex(x => new { x.MeterId, x.BillingMonth }).IsUnique().HasFilter("\"MeterId\" IS NOT NULL");
        builder.HasIndex(x => x.BillingMonth);
        builder.HasIndex(x => x.DueDate);
        builder.HasIndex(x => x.Status);
        builder.HasOne(x => x.Customer).WithMany(x => x.Bills).HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict).IsRequired();
        builder.HasOne(x => x.Meter).WithMany().HasForeignKey(x => x.MeterId).OnDelete(DeleteBehavior.Restrict);
    }
}
