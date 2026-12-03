using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MDMS.Infrastructure.Persistence.Configurations;

public sealed class EnterpriseSettingsConfiguration : IEntityTypeConfiguration<EnterpriseSettings>
{
    public void Configure(EntityTypeBuilder<EnterpriseSettings> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Key).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Value).HasMaxLength(4000).IsRequired();
        builder.HasIndex(x => x.Key).IsUnique();
    }
}
