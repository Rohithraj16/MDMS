using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MDMS.Infrastructure.Persistence.Configurations;

public sealed class NotificationDeliveryConfiguration : IEntityTypeConfiguration<NotificationDelivery>
{
    public void Configure(EntityTypeBuilder<NotificationDelivery> builder)
    {
        builder.HasKey(delivery => delivery.Id);
        builder.Property(delivery => delivery.Type).IsRequired();
        builder.Property(delivery => delivery.Channel).IsRequired();
        builder.Property(delivery => delivery.Subject).HasMaxLength(256).IsRequired();
        builder.Property(delivery => delivery.Content).HasMaxLength(4000).IsRequired();
        builder.Property(delivery => delivery.IsSent).IsRequired();
        builder.Property(delivery => delivery.CreatedAt).IsRequired();
        builder.Property(delivery => delivery.SentAt);
        builder.HasIndex(delivery => new { delivery.IsSent, delivery.CreatedAt });
        builder.HasIndex(delivery => new { delivery.UserId, delivery.CreatedAt });
        builder.HasOne(delivery => delivery.User).WithMany().HasForeignKey(delivery => delivery.UserId)
            .OnDelete(DeleteBehavior.Restrict).IsRequired();
    }
}
