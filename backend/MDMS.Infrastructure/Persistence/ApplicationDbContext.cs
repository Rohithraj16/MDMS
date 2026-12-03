using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Persistence;

public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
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
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(UserConfiguration).Assembly);
        base.OnModelCreating(modelBuilder);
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
