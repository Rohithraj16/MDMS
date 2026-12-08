using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace MDMS.Tests;

public sealed class IdentityForeignKeyModelTests
{
    [Fact]
    public void UserReferencesUseAspNetUsersAndAlertsDoNotReferenceUsers()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=localhost;Database=mdms_model_test;Username=test;Password=test")
            .Options;
        using var db = new ApplicationDbContext(options);

        AssertIdentityUserForeignKey<AuditLog>(db, nameof(AuditLog.UserId));
        AssertIdentityUserForeignKey<Bill>(db, nameof(Bill.CustomerId));
        AssertIdentityUserForeignKey<Meter>(db, nameof(Meter.OwnerUserId));
        AssertIdentityUserForeignKey<Notification>(db, nameof(Notification.UserId));
        AssertIdentityUserForeignKey<UserNotificationPreference>(db, nameof(UserNotificationPreference.UserId));
        AssertIdentityUserForeignKey<Zone>(db, nameof(Zone.AdminUserId));
        Assert.DoesNotContain(db.Model.FindEntityType(typeof(Alert))!.GetForeignKeys(), foreignKey =>
            foreignKey.Properties.Any(property => property.Name.EndsWith("UserId", StringComparison.Ordinal)));
    }

    private static void AssertIdentityUserForeignKey<TEntity>(ApplicationDbContext db, string propertyName)
        where TEntity : class
    {
        var entityType = db.Model.FindEntityType(typeof(TEntity))!;
        var foreignKey = Assert.Single(entityType.GetForeignKeys(), key =>
            key.Properties.Any(property => property.Name == propertyName));
        Assert.Equal("AspNetUsers", foreignKey.PrincipalEntityType.GetTableName());
    }
}
