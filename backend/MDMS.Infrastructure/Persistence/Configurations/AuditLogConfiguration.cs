using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MDMS.Infrastructure.Persistence.Configurations;

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Action).HasMaxLength(256).IsRequired();
        builder.Property(x => x.Resource).HasMaxLength(512).IsRequired();
        builder.Property(x => x.Status).IsRequired();
        builder.Property(x => x.Timestamp).IsRequired();
        builder.HasIndex(x => x.UserId);
        builder.HasIndex(x => x.Action);
        builder.HasIndex(x => x.Resource);
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.Timestamp);
        builder.HasIndex(x => new { x.UserId, x.Timestamp });
        builder.HasOne(x => x.User).WithMany(x => x.AuditLogs).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict).IsRequired();
    }
}
