using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MDMS.Infrastructure.Persistence.Configurations;

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.HasKey(payment => payment.Id);
        builder.Property(payment => payment.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(payment => payment.Method).IsRequired();
        builder.Property(payment => payment.Status).IsRequired();
        builder.Property(payment => payment.TransactionId).HasMaxLength(100).IsRequired();
        builder.Property(payment => payment.CreatedAt).IsRequired();
        builder.HasIndex(payment => payment.BillId);
        builder.HasIndex(payment => payment.CreatedAt);
        builder.HasIndex(payment => payment.TransactionId).IsUnique();
        builder.HasIndex(payment => payment.BillId).IsUnique().HasFilter("\"Status\" = 0");
        builder.HasOne(payment => payment.Bill).WithMany(bill => bill.Payments)
            .HasForeignKey(payment => payment.BillId).OnDelete(DeleteBehavior.Restrict).IsRequired();
    }
}
