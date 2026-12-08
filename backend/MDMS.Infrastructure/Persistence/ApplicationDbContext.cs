using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence.Configurations;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MDMS.Infrastructure.Persistence;

public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<User> DomainUsers => Set<User>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<Zone> Zones => Set<Zone>();
    public DbSet<Meter> Meters => Set<Meter>();
    public DbSet<MeterReading> MeterReadings => Set<MeterReading>();
    public DbSet<Bill> Bills => Set<Bill>();
    public DbSet<BillDay> BillDays => Set<BillDay>();
    public DbSet<Alert> Alerts => Set<Alert>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ZoneSettings> ZoneSettings => Set<ZoneSettings>();
    public DbSet<EnterpriseSettings> EnterpriseSettings => Set<EnterpriseSettings>();
    public DbSet<UserNotificationPreference> UserNotificationPreferences => Set<UserNotificationPreference>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        NormalizeTrackedValues();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        NormalizeTrackedValues();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(UserConfiguration).Assembly);

        // EF Core SQLite stores DateTimeOffset as text without native comparisons, ordering, or MAX translation.
        if (string.Equals(Database.ProviderName, "Microsoft.EntityFrameworkCore.Sqlite", StringComparison.Ordinal))
        {
            var utcTicksConverter = new ValueConverter<DateTimeOffset, long>(
                value => value.UtcTicks,
                ticks => new DateTimeOffset(ticks, TimeSpan.Zero));
            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                foreach (var property in entityType.GetProperties())
                {
                    if (property.ClrType == typeof(DateTimeOffset) ||
                        property.ClrType == typeof(DateTimeOffset?))
                    {
                        property.SetValueConverter(utcTicksConverter);
                    }
                }
            }
        }

        if (Database.IsNpgsql())
        {
            modelBuilder.Entity<AuditLog>()
                .HasOne<ApplicationUser>().WithMany(user => user.AuditLogs)
                .HasForeignKey(log => log.UserId).OnDelete(DeleteBehavior.Restrict).IsRequired();
            modelBuilder.Entity<Bill>()
                .HasOne<ApplicationUser>().WithMany(user => user.Bills)
                .HasForeignKey(bill => bill.CustomerId).OnDelete(DeleteBehavior.Restrict).IsRequired();
            modelBuilder.Entity<Meter>()
                .HasOne<ApplicationUser>().WithMany(user => user.OwnedMeters)
                .HasForeignKey(meter => meter.OwnerUserId).OnDelete(DeleteBehavior.Restrict).IsRequired();
            modelBuilder.Entity<Notification>()
                .HasOne<ApplicationUser>().WithMany(user => user.Notifications)
                .HasForeignKey(notification => notification.UserId).OnDelete(DeleteBehavior.Restrict).IsRequired();
            modelBuilder.Entity<UserNotificationPreference>()
                .HasOne<ApplicationUser>().WithMany(user => user.NotificationPreferences)
                .HasForeignKey(preference => preference.UserId).OnDelete(DeleteBehavior.Restrict).IsRequired();
            modelBuilder.Entity<Zone>()
                .HasOne<ApplicationUser>().WithMany(user => user.AdministeredZones)
                .HasForeignKey(zone => zone.AdminUserId).OnDelete(DeleteBehavior.Restrict).IsRequired(false);
            modelBuilder.Entity<Zone>()
                .Property(zone => zone.Version)
                .HasColumnName("xmin")
                .IsRowVersion();
        }
        else
        {
            modelBuilder.Entity<Zone>()
                .Property(zone => zone.Version)
                .HasDefaultValue(0u)
                .IsConcurrencyToken();
        }

        modelBuilder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(user => user.FullName).HasMaxLength(200).IsRequired();
            entity.Property(user => user.IsActive).HasDefaultValue(true).IsRequired();
            entity.Property(user => user.EmailNotificationsEnabled).HasDefaultValue(true).IsRequired();
            entity.Property(user => user.SmsNotificationsEnabled).HasDefaultValue(false).IsRequired();
            entity.Property(user => user.CreatedAtUtc)
                .HasColumnType("timestamp with time zone")
                .HasDefaultValueSql("CURRENT_TIMESTAMP")
                .IsRequired();
            entity.Property(user => user.DeactivatedAtUtc).HasColumnType("timestamp with time zone");
            entity.HasIndex(user => user.NormalizedEmail).IsUnique();
            entity.HasOne(user => user.Zone)
                .WithMany()
                .HasForeignKey(user => user.ZoneId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<IdentityRole<Guid>>().HasData(
            new IdentityRole<Guid>
            {
                Id = Guid.Parse("c6fca4cb-ff6d-46b3-a5ad-dfdc4fab4901"),
                Name = "EnterpriseAdmin",
                NormalizedName = "ENTERPRISEADMIN",
                ConcurrencyStamp = "c6fca4cb-ff6d-46b3-a5ad-dfdc4fab4901"
            },
            new IdentityRole<Guid>
            {
                Id = Guid.Parse("c6fca4cb-ff6d-46b3-a5ad-dfdc4fab4902"),
                Name = "ZoneAdmin",
                NormalizedName = "ZONEADMIN",
                ConcurrencyStamp = "c6fca4cb-ff6d-46b3-a5ad-dfdc4fab4902"
            },
            new IdentityRole<Guid>
            {
                Id = Guid.Parse("c6fca4cb-ff6d-46b3-a5ad-dfdc4fab4903"),
                Name = "EndUser",
                NormalizedName = "ENDUSER",
                ConcurrencyStamp = "c6fca4cb-ff6d-46b3-a5ad-dfdc4fab4903"
            });
    }

    private void NormalizeTrackedValues()
    {
        foreach (var entry in ChangeTracker.Entries()
                     .Where(entry => entry.State is EntityState.Added or EntityState.Modified))
        {
            if (entry.Entity is User user)
            {
                user.Email = User.NormalizeEmail(user.Email);
            }

            foreach (var property in entry.Properties)
            {
                if (property.CurrentValue is DateTimeOffset dateTimeOffset)
                {
                    property.CurrentValue = dateTimeOffset.ToUniversalTime();
                }
            }
        }
    }
}
