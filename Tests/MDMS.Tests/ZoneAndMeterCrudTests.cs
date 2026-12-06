using MDMS.API.Controllers;
using MDMS.API.Security;
using MDMS.Application.Meters;
using MDMS.Application.Zones;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class ZoneAndMeterCrudTests
{
    [Fact]
    public async Task MeterService_CreateUpdateStatus_EnforcesZoneScopeUniquenessAndCustomerZoneMatch()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        var entUser = NewUser("Enterprise", Role.Enterprise);
        var adminA = NewUser("Admin A", Role.ZoneAdmin);
        var adminB = NewUser("Admin B", Role.ZoneAdmin);
        dbContext.DomainUsers.AddRange(entUser, adminA, adminB);
        await dbContext.SaveChangesAsync();

        var zoneA = NewZone("Zone A", adminA.Id);
        var zoneB = NewZone("Zone B", adminB.Id);
        var inactiveZone = NewZone("Zone Inactive", adminA.Id, ZoneStatus.Inactive);
        dbContext.Zones.AddRange(zoneA, zoneB, inactiveZone);
        await dbContext.SaveChangesAsync();

        adminA.ZoneId = zoneA.Id;
        adminB.ZoneId = zoneB.Id;
        var custA = NewUser("Customer A", Role.EndUser, zoneA.Id);
        var custB = NewUser("Customer B", Role.EndUser, zoneB.Id);
        var custInactiveZone = NewUser("Customer Inactive", Role.EndUser, inactiveZone.Id);
        dbContext.DomainUsers.AddRange(custA, custB, custInactiveZone);
        await dbContext.SaveChangesAsync();

        var zaService = new MeterService(dbContext, new TestCurrentUser(Role.ZoneAdmin, adminA.Id, zoneA.Id), TimeProvider.System);
        var entService = new MeterService(dbContext, new TestCurrentUser(Role.Enterprise, entUser.Id), TimeProvider.System);

        // Cross-zone create blocked for ZoneAdmin A
        var crossCreate = await zaService.CreateAsync(new CreateMeterRequest("MTR-B1", custB.Id, zoneB.Id));
        Assert.Equal(MeterMutationOutcome.Forbidden, crossCreate.Outcome);

        // Mismatched customer-zone rejected for Enterprise
        var mismatch = await entService.CreateAsync(new CreateMeterRequest("MTR-MIS", custA.Id, zoneB.Id));
        Assert.Equal(MeterMutationOutcome.ValidationError, mismatch.Outcome);
        Assert.True(mismatch.FieldErrors?.ContainsKey("customerId"));

        // Inactive zone rejected
        var inactiveZoneRes = await entService.CreateAsync(new CreateMeterRequest("MTR-INACT", custInactiveZone.Id, inactiveZone.Id));
        Assert.Equal(MeterMutationOutcome.ValidationError, inactiveZoneRes.Outcome);

        // ZoneAdmin A creates meter in Zone A without explicit zoneId (resolved from customer)
        var created = await zaService.CreateAsync(new CreateMeterRequest("MTR-A01", custA.Id));
        Assert.Equal(MeterMutationOutcome.Success, created.Outcome);
        Assert.NotNull(created.Meter);
        Assert.Equal(zoneA.Id, created.Meter.ZoneId);

        // Duplicate meter number (case-insensitive) returns Conflict
        var duplicate = await entService.CreateAsync(new CreateMeterRequest("mtr-a01", custA.Id, zoneA.Id));
        Assert.Equal(MeterMutationOutcome.Conflict, duplicate.Outcome);

        // Enterprise creates meter in Zone B; ZoneAdmin A cannot edit or change its status
        var createdB = await entService.CreateAsync(new CreateMeterRequest("MTR-B01", custB.Id, zoneB.Id));
        Assert.Equal(MeterMutationOutcome.Success, createdB.Outcome);

        var crossEdit = await zaService.UpdateAsync(
            createdB.Meter!.Id,
            new UpdateMeterRequest("MTR-B01-X", custB.Id, zoneB.Id, TariffCategory.Residential, MeterStatus.Active));
        Assert.Equal(MeterMutationOutcome.Forbidden, crossEdit.Outcome);

        var crossStatus = await zaService.UpdateStatusAsync(createdB.Meter.Id, MeterStatus.Inactive);
        Assert.Equal(MeterMutationOutcome.Forbidden, crossStatus.Outcome);

        // ZoneAdmin A edits and deactivates own meter cleanly
        var editedA = await zaService.UpdateAsync(
            created.Meter.Id,
            new UpdateMeterRequest("MTR-A01-REV", custA.Id, zoneA.Id, TariffCategory.Commercial, MeterStatus.Faulty));
        Assert.Equal(MeterMutationOutcome.Success, editedA.Outcome);
        Assert.Equal(TariffCategory.Commercial, editedA.Meter!.TariffCategory);
        Assert.Equal(MeterStatus.Faulty, editedA.Meter.Status);

        var deactivatedA = await zaService.UpdateStatusAsync(created.Meter.Id, MeterStatus.Inactive);
        Assert.Equal(MeterMutationOutcome.Success, deactivatedA.Outcome);
        Assert.Equal(MeterStatus.Inactive, deactivatedA.Meter!.Status);

        // Verify Authorize policies on write endpoints
        Assert.Equal(AuthorizationPolicies.EnterpriseAdminOnly, typeof(ZonesController).GetMethod(nameof(ZonesController.Create))!
            .GetCustomAttributes(typeof(AuthorizeAttribute), false).Cast<AuthorizeAttribute>().Single().Policy);
        Assert.Equal(AuthorizationPolicies.ZoneAdminOrAbove, typeof(MetersController).GetMethod(nameof(MetersController.Create))!
            .GetCustomAttributes(typeof(AuthorizeAttribute), false).Cast<AuthorizeAttribute>().Single().Policy);

        // Audit logs persisted
        var zaAudits = await dbContext.AuditLogs.CountAsync(a => a.UserId == adminA.Id);
        Assert.Equal(3, zaAudits);
    }

    private static User NewUser(string name, Role role, Guid? zoneId = null, bool isActive = true) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Email = $"{Guid.NewGuid():N}@test.local",
        PasswordHash = "test-hash",
        Phone = "+919000000000",
        Role = role,
        ZoneId = zoneId,
        IsActive = isActive
    };

    private static Zone NewZone(string name, Guid adminId, ZoneStatus status = ZoneStatus.Active) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Location = "Coastal Region",
        Pincode = "575001",
        AdminUserId = adminId,
        Status = status
    };
}
