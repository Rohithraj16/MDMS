using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MDMS.Infrastructure.Persistence.Configurations;

public sealed class ProfileChangeRequestConfiguration : IEntityTypeConfiguration<ProfileChangeRequest>
{
    public void Configure(EntityTypeBuilder<ProfileChangeRequest> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.RequesterRole).IsRequired();
        builder.Property(x => x.CurrentName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.CurrentEmail).HasMaxLength(320).IsRequired();
        builder.Property(x => x.CurrentPhone).HasMaxLength(32).IsRequired();
        builder.Property(x => x.RequestedName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.RequestedEmail).HasMaxLength(320).IsRequired();
        builder.Property(x => x.RequestedPhone).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.Property(x => x.Status).IsRequired();
        builder.Property(x => x.ReviewerNote).HasMaxLength(500);
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.ReviewedAt);

        builder.HasIndex(x => x.UserId);
        builder.HasIndex(x => x.ZoneId);
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => new { x.Status, x.CreatedAt });
        builder.HasIndex(x => new { x.UserId, x.CreatedAt });

        builder.HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
        builder.HasOne(x => x.Zone)
            .WithMany()
            .HasForeignKey(x => x.ZoneId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);
        builder.HasOne(x => x.ReviewedByUser)
            .WithMany()
            .HasForeignKey(x => x.ReviewedByUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);
    }
}
