using System.Text;
using MDMS.Application.Imports;
using MDMS.Application.Users;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Imports;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Users;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class CsvImportExportAndBulkTests
{
    [Fact]
    public async Task CustomerCsvImport_ValidatesZoneScope_Duplicates_AndPersistsTransactionally()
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

        var zoneA = NewZone("Mangalore", adminA.Id);
        var zoneB = NewZone("Udupi", adminB.Id);
        dbContext.Zones.AddRange(zoneA, zoneB);
        await dbContext.SaveChangesAsync();

        adminA.ZoneId = zoneA.Id;
        adminB.ZoneId = zoneB.Id;
        var existingCustomer = NewUser("Existing", Role.EndUser, zoneA.Id, "existing@test.local");
        dbContext.DomainUsers.Add(existingCustomer);
        await dbContext.SaveChangesAsync();

        var service = new CsvImportService(
            dbContext,
            new TestCurrentUser(Role.ZoneAdmin, adminA.Id, zoneA.Id),
            TimeProvider.System);

        // Invalid CSV (duplicate email + existing email + cross-zone attempt)
        const string badCsv = """
            Name,Email,Phone,ZoneName
            Alice,alice@test.local,+919876543210,Mangalore
            Bob,existing@test.local,+919876543211,Mangalore
            Carol,carol@test.local,+919876543212,Udupi
            Dup,alice@test.local,+919876543213,Mangalore
            """;
        await using var badStream = new MemoryStream(Encoding.UTF8.GetBytes(badCsv));
        var badPreview = await service.PreviewCustomersAsync("customers.csv", badCsv.Length, badStream);

        Assert.False(badPreview.IsValid);
        Assert.Equal(4, badPreview.TotalRows);
        Assert.Equal(3, badPreview.ErrorCount);
        // Preview must not persist anything
        Assert.Equal(3, await dbContext.DomainUsers.CountAsync());

        // Confirm with errors must fail all-or-nothing
        var failedConfirm = await service.ConfirmCustomersAsync(new CustomerImportConfirmRequest(
            badPreview.Rows.Select(r => new CustomerImportRowInput(r.RowNumber, r.Name, r.Email, r.Phone, r.ResolvedZoneName)).ToList()));
        Assert.False(failedConfirm.Succeeded);
        Assert.Equal(0, failedConfirm.ImportedCount);
        Assert.Equal(3, await dbContext.DomainUsers.CountAsync());

        // Valid CSV for ZoneAdmin (even without ZoneName column -> derived from ZoneAdmin's zone)
        const string goodCsv = """
            Name,Email,Phone
            Alice,alice@test.local,+919876543210
            Dan,dan@test.local,+919876543214
            """;
        await using var goodStream = new MemoryStream(Encoding.UTF8.GetBytes(goodCsv));
        var goodPreview = await service.PreviewCustomersAsync("customers.csv", goodCsv.Length, goodStream);
        Assert.True(goodPreview.IsValid);
        Assert.All(goodPreview.Rows, r => Assert.Equal(zoneA.Id, r.ResolvedZoneId));

        var commit = await service.ConfirmCustomersAsync(new CustomerImportConfirmRequest(
            goodPreview.Rows.Select(r => new CustomerImportRowInput(r.RowNumber, r.Name, r.Email, r.Phone, r.ResolvedZoneName)).ToList()));
        Assert.True(commit.Succeeded);
        Assert.Equal(2, commit.ImportedCount);
        Assert.Equal(5, await dbContext.DomainUsers.CountAsync());
        Assert.True(await dbContext.AuditLogs.AnyAsync(a => a.Action == "Imported"));

        var enterpriseService = new CsvImportService(
            dbContext,
            new TestCurrentUser(Role.Enterprise, Guid.NewGuid(), null),
            TimeProvider.System);
        await using var enterpriseStream = new MemoryStream(Encoding.UTF8.GetBytes("Name,Email,Phone,ZoneName\nEnt,ent@test.local,+919876543219,Mangalore\n"));
        await Assert.ThrowsAsync<MDMS.Application.Common.InvalidPagedQueryException>(
            () => enterpriseService.PreviewCustomersAsync("customers.csv", 120, enterpriseStream));
    }

    [Fact]
    public async Task MeterCsvImport_ValidatesCustomerAndZoneRelationships()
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

        var zoneA = NewZone("Mangalore", adminA.Id);
        var zoneB = NewZone("Udupi", adminB.Id);
        dbContext.Zones.AddRange(zoneA, zoneB);
        await dbContext.SaveChangesAsync();

        var customerA = NewUser("Cust A", Role.EndUser, zoneA.Id, "custa@test.local");
        var customerB = NewUser("Cust B", Role.EndUser, zoneB.Id, "custb@test.local");
        dbContext.DomainUsers.AddRange(customerA, customerB);
        await dbContext.SaveChangesAsync();

        var service = new CsvImportService(
            dbContext,
            new TestCurrentUser(Role.ZoneAdmin, adminA.Id, zoneA.Id),
            TimeProvider.System);

        const string csv = """
            MeterNumber,CustomerEmail,TariffCategory,InitialReading
            MTR-9001,custa@test.local,Commercial,120.5
            MTR-9002,custb@test.local,Residential,10
            """;
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var preview = await service.PreviewMetersAsync("meters.csv", csv.Length, stream);

        Assert.False(preview.IsValid);
        Assert.True(preview.Rows[0].IsValid);
        Assert.False(preview.Rows[1].IsValid);
        Assert.Contains("assigned zone", preview.Rows[1].Errors[0]);

        var validCsv = """
            MeterNumber,CustomerEmail,TariffCategory,InitialReading
            MTR-9001,custa@test.local,Commercial,120.5
            """;
        await using var validStream = new MemoryStream(Encoding.UTF8.GetBytes(validCsv));
        var validPreview = await service.PreviewMetersAsync("meters.csv", validCsv.Length, validStream);
        Assert.True(validPreview.IsValid);

        var confirm = await service.ConfirmMetersAsync(new MeterImportConfirmRequest(
            validPreview.Rows.Select(r => new MeterImportRowInput(
                r.RowNumber, r.MeterNumber, r.CustomerEmail, r.TariffCategory?.ToString(), r.Status?.ToString(),
                r.InitialReading?.ToString(), r.InstalledDate?.ToString("O"), r.ResolvedZoneName)).ToList()));
        Assert.True(confirm.Succeeded);
        Assert.Equal(1, confirm.ImportedCount);
        var savedMeter = await dbContext.Meters.SingleAsync();
        Assert.Equal(zoneA.Id, savedMeter.ZoneId);
        Assert.Equal(customerA.Id, savedMeter.OwnerUserId);
    }

    [Fact]
    public async Task BulkDeactivate_EnforcesZoneScope_UpdatesTimestamps_AndWritesAuditLogs()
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

        var zoneA = NewZone("Zone A", adminA.Id);
        var zoneB = NewZone("Zone B", adminB.Id);
        dbContext.Zones.AddRange(zoneA, zoneB);
        await dbContext.SaveChangesAsync();

        var targetInZone = NewUser("Target In Zone", Role.EndUser, zoneA.Id);
        var alreadyInactive = NewUser("Already Inactive", Role.EndUser, zoneA.Id);
        alreadyInactive.IsActive = false;
        alreadyInactive.DeactivatedAt = DateTimeOffset.UtcNow.AddDays(-5);
        var crossZoneUser = NewUser("Cross Zone", Role.EndUser, zoneB.Id);
        dbContext.DomainUsers.AddRange(targetInZone, alreadyInactive, crossZoneUser);
        await dbContext.SaveChangesAsync();

        var service = new UserBulkService(
            dbContext,
            new TestCurrentUser(Role.ZoneAdmin, adminA.Id, zoneA.Id),
            TimeProvider.System);

        var missingId = Guid.NewGuid();
        var result = await service.BulkDeactivateAsync(new BulkDeactivateUsersRequest(
            [targetInZone.Id, alreadyInactive.Id, crossZoneUser.Id, adminA.Id, missingId]));

        Assert.Equal(5, result.TotalRequested);
        Assert.Equal(1, result.DeactivatedCount);
        Assert.Equal(1, result.AlreadyDeactivatedCount);
        Assert.Equal(3, result.FailedCount);

        var refreshedTarget = await dbContext.DomainUsers.SingleAsync(u => u.Id == targetInZone.Id);
        Assert.False(refreshedTarget.IsActive);
        Assert.NotNull(refreshedTarget.DeactivatedAt);

        var refreshedCrossZone = await dbContext.DomainUsers.SingleAsync(u => u.Id == crossZoneUser.Id);
        Assert.True(refreshedCrossZone.IsActive);

        Assert.Equal(3, await dbContext.AuditLogs.CountAsync());
    }

    private static User NewUser(string name, Role role, Guid? zoneId = null, string? email = null) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Email = email ?? $"{Guid.NewGuid():N}@test.local",
        PasswordHash = "test-hash",
        Phone = "+919000000000",
        Role = role,
        ZoneId = zoneId,
        IsActive = true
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
