using System.Text;
using MDMS.Application.Common;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using MDMS.Infrastructure.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class AuditLogAndUserStatsTests
{
    [Fact]
    public async Task AuditLogQueries_EnforcesZoneAdminScope_Filters_AndNeutralizesCsvFormulas()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        var adminA = NewUser("Admin A", Role.ZoneAdmin);
        var adminB = NewUser("Admin B", Role.ZoneAdmin);
        dbContext.DomainUsers.AddRange(adminA, adminB);
        await dbContext.SaveChangesAsync();
        dbContext.Users.AddRange(NewIdentityUser(adminA), NewIdentityUser(adminB));
        await dbContext.SaveChangesAsync();

        var zoneA = NewZone("Zone A", adminA.Id);
        var zoneB = NewZone("Zone B", adminB.Id);
        dbContext.Zones.AddRange(zoneA, zoneB);
        await dbContext.SaveChangesAsync();

        adminA.ZoneId = zoneA.Id;
        adminB.ZoneId = zoneB.Id;
        var identityAdminA = await dbContext.Users.SingleAsync(user => user.Id == adminA.Id);
        identityAdminA.ZoneId = zoneA.Id;
        var identityAdminB = await dbContext.Users.SingleAsync(user => user.Id == adminB.Id);
        identityAdminB.ZoneId = zoneB.Id;
        var userA = NewUser("User A", Role.EndUser, zoneA.Id);
        var userB = NewUser("User B", Role.EndUser, zoneB.Id);
        dbContext.DomainUsers.AddRange(userA, userB);
        await dbContext.SaveChangesAsync();
        dbContext.Users.AddRange(NewIdentityUser(userA), NewIdentityUser(userB));
        await dbContext.SaveChangesAsync();

        var ts = new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);
        dbContext.AuditLogs.AddRange(
            new AuditLog
            {
                UserId = userA.Id,
                Action = "=HYPERLINK(\"http://evil\")",
                Resource = "Meter:A-01",
                Status = AuditLogStatus.Success,
                Timestamp = ts
            },
            new AuditLog
            {
                UserId = userB.Id,
                Action = "Updated",
                Resource = "Meter:B-01",
                Status = AuditLogStatus.Failure,
                Timestamp = ts.AddDays(1)
            });
        await dbContext.SaveChangesAsync();

        var zoneAdminQueries = new AuditLogQueries(
            dbContext,
            new TestCurrentUser(Role.ZoneAdmin, adminA.Id, zoneA.Id));
        var scoped = await zoneAdminQueries.GetPagedAsync(new PagedQuery());
        Assert.Equal(1, scoped.TotalCount);
        Assert.Equal("Meter:A-01", Assert.Single(scoped.Items).Resource);

        var csvBytes = await zoneAdminQueries.ExportCsvAsync(new PagedQuery());
        var csv = Encoding.UTF8.GetString(csvBytes);
        Assert.Contains("'=HYPERLINK", csv);
        Assert.DoesNotContain("Meter:B-01", csv);

        var enterpriseQueries = new AuditLogQueries(dbContext, new TestCurrentUser(Role.Enterprise));
        var all = await enterpriseQueries.GetPagedAsync(new PagedQuery());
        Assert.Equal(2, all.TotalCount);
    }

    [Fact]
    public async Task UserQueries_GetStatusSummaryAsync_ComputesYearEndSnapshotCorrectly()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        // 1. Created in 2024, still active
        var active2024 = NewUser("Active 2024", Role.EndUser);
        active2024.CreatedAt = Utc(2024, 3, 1);

        // 2. Created in 2024, deactivated in 2025 -> active at 2024-12-31, deactivated at 2025-12-31
        var deact2025 = NewUser("Deact 2025", Role.EndUser);
        deact2025.CreatedAt = Utc(2024, 5, 1);
        deact2025.IsActive = false;
        deact2025.DeactivatedAt = Utc(2025, 8, 15);

        // 3. Created in 2026 -> excluded from 2024 and 2025 snapshots
        var created2026 = NewUser("Created 2026", Role.EndUser);
        created2026.CreatedAt = Utc(2026, 2, 10);

        dbContext.DomainUsers.AddRange(active2024, deact2025, created2026);
        await dbContext.SaveChangesAsync();

        var queries = new UserQueries(dbContext, new TestCurrentUser(Role.Enterprise));

        var snap2024 = await queries.GetStatusSummaryAsync(2024);
        Assert.Equal(2, snap2024.Active);
        Assert.Equal(0, snap2024.Deactivated);

        var snap2025 = await queries.GetStatusSummaryAsync(2025);
        Assert.Equal(1, snap2025.Active);
        Assert.Equal(1, snap2025.Deactivated);

        var snap2026 = await queries.GetStatusSummaryAsync(2026);
        Assert.Equal(2, snap2026.Active);
        Assert.Equal(1, snap2026.Deactivated);

        await Assert.ThrowsAsync<InvalidPagedQueryException>(() => queries.GetStatusSummaryAsync(0));
    }

    private static DateTimeOffset Utc(int year, int month, int day) =>
        new(year, month, day, 12, 0, 0, TimeSpan.Zero);

    private static User NewUser(string name, Role role, Guid? zoneId = null) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Email = $"{Guid.NewGuid():N}@test.local",
        PasswordHash = "test-hash",
        Phone = "+919000000000",
        Role = role,
        ZoneId = zoneId,
        IsActive = true
    };

    private static ApplicationUser NewIdentityUser(User user) => new()
    {
        Id = user.Id,
        UserName = user.Email,
        NormalizedUserName = user.Email.ToUpperInvariant(),
        Email = user.Email,
        NormalizedEmail = user.Email.ToUpperInvariant(),
        FullName = user.Name,
        ZoneId = user.ZoneId,
        IsActive = user.IsActive,
        LockoutEnabled = true
    };

    private static Zone NewZone(string name, Guid adminId) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Location = "Test",
        Pincode = "575001",
        AdminUserId = adminId,
        Status = ZoneStatus.Active
    };
}
