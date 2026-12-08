using System.Text;
using MDMS.API.Controllers;
using MDMS.Application.Common;
using MDMS.Application.Dashboards;
using MDMS.Application.Notifications;
using MDMS.Application.Reports;
using MDMS.Application.Settings;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Authorization;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using MDMS.Infrastructure.Repositories;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class ReportsNotificationsSettingsAndMapTests
{
    [Fact]
    public async Task Notifications_EnforceOwnership_PersistReadState_AndBlockCrossUserAccess()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        var userA = NewUser("User A", Role.EndUser);
        var userB = NewUser("User B", Role.EndUser);
        dbContext.DomainUsers.AddRange(userA, userB);
        await dbContext.SaveChangesAsync();
        await AddIdentityUsersAsync(dbContext, userA, userB);

        var n1 = new Notification { UserId = userA.Id, Type = NotificationType.Billing, Message = "Bill ready", IsRead = false, CreatedAt = DateTimeOffset.UtcNow };
        var n2 = new Notification { UserId = userA.Id, Type = NotificationType.System, Message = "Welcome", IsRead = false, CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-1) };
        var nB = new Notification { UserId = userB.Id, Type = NotificationType.MeterAlert, Message = "Other user", IsRead = false, CreatedAt = DateTimeOffset.UtcNow };
        dbContext.Notifications.AddRange(n1, n2, nB);
        await dbContext.SaveChangesAsync();

        var queries = new NotificationQueries(dbContext);
        var currentEndUser = new TestCurrentUser(Role.EndUser, userA.Id);
        var controller = new NotificationsController(
            queries,
            currentEndUser,
            new ResourceAccessService(dbContext, currentEndUser))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        // Cross-user read attempt -> 403
        var crossUserGet = await controller.GetUnreadCount(userB.Id, CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(crossUserGet.Result).StatusCode);

        // Cross-user mark-as-read -> 403
        var crossUserMark = await controller.MarkAsRead(nB.Id, CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(crossUserMark.Result).StatusCode);

        // Mark own notification as read -> persists
        var markOne = await controller.MarkAsRead(n1.Id, CancellationToken.None);
        var okOne = Assert.IsType<OkObjectResult>(markOne.Result);
        Assert.True(Assert.IsType<NotificationDto>(okOne.Value).IsRead);

        var unreadCount = await queries.GetUnreadCountAsync(userA.Id);
        Assert.Equal(1, unreadCount);

        // Mark all as read
        var markAll = await controller.MarkAllAsRead(CancellationToken.None);
        var okAll = Assert.IsType<OkObjectResult>(markAll.Result);
        Assert.Equal(1, Assert.IsType<MarkAllNotificationsReadDto>(okAll.Value).MarkedCount);
        Assert.Equal(0, await queries.GetUnreadCountAsync(userA.Id));
    }

    [Fact]
    public async Task SettingsAndPreferences_PersistAndEnforceRoleAndZoneScope()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        var adminA = NewUser("Admin A", Role.ZoneAdmin);
        var adminB = NewUser("Admin B", Role.ZoneAdmin);
        var endUser = NewUser("End User", Role.EndUser);
        dbContext.DomainUsers.AddRange(adminA, adminB, endUser);
        await dbContext.SaveChangesAsync();
        await AddIdentityUsersAsync(dbContext, adminA, adminB, endUser);

        var zoneA = NewZone("Zone A", adminA.Id);
        var zoneB = NewZone("Zone B", adminB.Id);
        dbContext.Zones.AddRange(zoneA, zoneB);
        dbContext.EnterpriseSettings.Add(new EnterpriseSettings { Key = "BillingCurrency", Value = "INR" });
        await dbContext.SaveChangesAsync();

        var queries = new SettingsQueries(dbContext, TimeProvider.System);
        var currentAdminA = new TestCurrentUser(Role.ZoneAdmin, adminA.Id, zoneA.Id);
        var zoneController = new SettingsController(
            queries,
            new ResourceAccessService(dbContext, currentAdminA),
            currentAdminA,
            null!)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        // Cross-zone PUT forbidden
        var crossZonePut = await zoneController.UpdateZone(
            new UpdateZoneSettingsRequest(zoneB.Id, 150, 190, 250, true, true, true),
            zoneB.Id,
            CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(crossZonePut.Result).StatusCode);

        // Own zone PUT persists
        var ownZonePut = await zoneController.UpdateZone(
            new UpdateZoneSettingsRequest(zoneA.Id, 225, 195, 255, true, true, false, TariffCategory.Commercial),
            zoneA.Id,
            CancellationToken.None);
        var savedZone = Assert.IsType<ZoneSettingsDto>(Assert.IsType<OkObjectResult>(ownZonePut.Result).Value);
        Assert.Equal(225m, savedZone.HighConsumption);
        Assert.True(savedZone.SmsNotificationsEnabled);
        Assert.False(savedZone.InAppNotificationsEnabled);

        // Notification preferences GET + PUT
        var currentEndUser = new TestCurrentUser(Role.EndUser, endUser.Id);
        var prefsController = new SettingsController(
            queries,
            new ResourceAccessService(dbContext, currentEndUser),
            currentEndUser,
            null!)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var updatedPrefsResult = await prefsController.UpdateNotificationPreferences(
            new UpdateNotificationPreferencesRequest(false, true, [new NotificationTypePreferenceDto(NotificationType.Billing, false)]),
            null,
            CancellationToken.None);
        var savedPrefs = Assert.IsType<NotificationPreferencesDto>(Assert.IsType<OkObjectResult>(updatedPrefsResult.Result).Value);
        Assert.False(savedPrefs.EmailEnabled);
        Assert.True(savedPrefs.SmsEnabled);
        Assert.False(Assert.Single(savedPrefs.Preferences).IsEnabled);

        // Enterprise settings PUT
        var updatedEnt = await queries.UpdateEnterpriseSettingsAsync(
            new UpdateEnterpriseSettingsRequest("USD", 180, 60, 730, "UTC", "hi", false, true, true),
            adminA.Id);
        Assert.Equal("USD", updatedEnt.Currency);
        Assert.Equal(180, updatedEnt.DataRetentionDays);
        Assert.Equal("UTC", updatedEnt.TimeZone);
    }

    [Fact]
    public void SimplePdfDocument_GeneratesValidPdfWithHeaderMetadata()
    {
        var doc = new SimplePdfDocument(
            "Zone Consumption Report",
            "Zone: Mangalore",
            "2026-12-01 to 2026-12-06",
            new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
        doc.AddKeyValue("Total Consumption (kWh)", "123.45");
        doc.AddSectionHeading("Daily Usage");
        doc.AddTable(["Date", "kWh"], [180, 120], [["2026-12-01", "45.5"]]);

        var bytes = doc.ToBytes();
        var text = Encoding.ASCII.GetString(bytes);
        Assert.StartsWith("%PDF-1.4", text);
        Assert.EndsWith("%%EOF\n", text);
        Assert.Contains("Zone Consumption Report", text);
        Assert.Contains("2026-12-01 to 2026-12-06", text);
    }

    [Fact]
    public async Task DashboardQueries_ReturnsZeroFilledBucketsForEmptyPeriods_AndEnterpriseMapHandlesNullCoordinates()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        var admin = NewUser("Admin", Role.ZoneAdmin);
        dbContext.DomainUsers.Add(admin);
        await dbContext.SaveChangesAsync();
        await AddIdentityUsersAsync(dbContext, admin);

        var withCoords = NewZone("Coastal", admin.Id, 12.9141m, 74.8560m);
        var withoutCoords = NewZone("Unmapped", admin.Id, null, null);
        dbContext.Zones.AddRange(withCoords, withoutCoords);
        await dbContext.SaveChangesAsync();

        var customer = NewUser("Cust", Role.EndUser, withCoords.Id);
        dbContext.DomainUsers.Add(customer);
        await dbContext.SaveChangesAsync();
        await AddIdentityUsersAsync(dbContext, customer);

        var asOf = new DateTimeOffset(2026, 2, 15, 10, 0, 0, TimeSpan.Zero); // Feb 2026 (28 days -> 4 weeks)
        var queries = new DashboardQueries(dbContext, new FixedClock(asOf));

        var day = await queries.GetConsumptionAsync(ConsumptionScope.Enterprise, null, ConsumptionRange.Day);
        var week = await queries.GetConsumptionAsync(ConsumptionScope.Enterprise, null, ConsumptionRange.Week);
        var month = await queries.GetConsumptionAsync(ConsumptionScope.Enterprise, null, ConsumptionRange.Month);
        var year = await queries.GetConsumptionAsync(ConsumptionScope.Enterprise, null, ConsumptionRange.Year);

        Assert.NotNull(day);
        Assert.Equal(24, day.Count);
        Assert.All(day, p => Assert.Equal(0m, p.ValueKwh));

        Assert.NotNull(week);
        Assert.Equal(7, week.Count);
        Assert.All(week, p => Assert.Equal(0m, p.ValueKwh));

        Assert.NotNull(month);
        Assert.Equal(4, month.Count);
        Assert.All(month, p => Assert.Equal(0m, p.ValueKwh));

        Assert.NotNull(year);
        Assert.Equal(12, year.Count);
        Assert.All(year, p => Assert.Equal(0m, p.ValueKwh));

        var map = await queries.GetEnterpriseMapAsync();
        Assert.Equal(2, map.Count);
        var coastalMarker = Assert.Single(map, z => z.ZoneId == withCoords.Id);
        Assert.Equal(12.9141, coastalMarker.Latitude);
        Assert.Equal(1, coastalMarker.CustomerCount);

        var unmappedMarker = Assert.Single(map, z => z.ZoneId == withoutCoords.Id);
        Assert.Null(unmappedMarker.Latitude);
        Assert.Null(unmappedMarker.Longitude);
    }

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

    private static async Task AddIdentityUsersAsync(ApplicationDbContext dbContext, params User[] users)
    {
        var roleNames = users.Select(user => user.Role == Role.Enterprise ? "EnterpriseAdmin" : user.Role.ToString())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var roles = new Dictionary<string, IdentityRole<Guid>>(StringComparer.Ordinal);
        foreach (var name in roleNames)
        {
            var role = dbContext.Roles.Local.FirstOrDefault(candidate => candidate.Name == name)
                ?? await dbContext.Roles.SingleOrDefaultAsync(candidate => candidate.Name == name)
                ?? new IdentityRole<Guid> { Id = Guid.NewGuid(), Name = name, NormalizedName = name.ToUpperInvariant() };
            if (dbContext.Entry(role).State == EntityState.Detached)
                dbContext.Roles.Add(role);
            roles.Add(name, role);
        }
        dbContext.Users.AddRange(users.Select(user => new ApplicationUser
        {
            Id = user.Id,
            FullName = user.Name,
            Email = user.Email,
            NormalizedEmail = user.Email.ToUpperInvariant(),
            UserName = user.Email,
            NormalizedUserName = user.Email.ToUpperInvariant(),
            ZoneId = user.ZoneId
        }));
        dbContext.UserRoles.AddRange(users.Select(user => new IdentityUserRole<Guid>
        {
            UserId = user.Id,
            RoleId = roles[user.Role == Role.Enterprise ? "EnterpriseAdmin" : user.Role.ToString()].Id
        }));
        await dbContext.SaveChangesAsync();
    }

    private static Zone NewZone(string name, Guid adminId, decimal? lat = 12.9m, decimal? lng = 74.8m) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Location = "Test",
        Pincode = "575001",
        Latitude = lat,
        Longitude = lng,
        AdminUserId = adminId,
        Status = ZoneStatus.Active
    };

    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
