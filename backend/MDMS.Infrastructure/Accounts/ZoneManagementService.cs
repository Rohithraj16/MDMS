using System.Security.Cryptography;
using System.Data;
using System.ComponentModel.DataAnnotations;
using MDMS.Application.Access;
using MDMS.Application.Accounts;
using MDMS.Application.Zones;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MDMS.Infrastructure.Accounts;

public sealed class ZoneManagementService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    IPasswordWorkflowService passwordWorkflowService,
    TimeProvider timeProvider) : IZoneManagementService
{
    public async Task<ZoneManagementResult<ZoneDto>> CreateAsync(
        CreateZoneCommand command,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId is not Guid actorId)
            return new(ZoneManagementOutcome.Failed, Errors: ["The authenticated user could not be identified."]);

        if (command.Admin is not null)
        {
            if (!string.IsNullOrWhiteSpace(command.Admin.PhoneNumber)
                && !new PhoneAttribute().IsValid(command.Admin.PhoneNumber))
                return new(ZoneManagementOutcome.ValidationError, Errors: ["The Zone Admin phone number is invalid."]);

            var adminEmail = User.NormalizeEmail(command.Admin.Email);
            if (await userManager.FindByEmailAsync(adminEmail) is not null)
                return new(ZoneManagementOutcome.InvalidAdmin, Errors: ["An account with this email address already exists."]);
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var zone = new Zone
        {
            Name = command.Name.Trim(),
            Location = command.Location.Trim(),
            Pincode = command.Pincode.Trim(),
            Latitude = command.Latitude,
            Longitude = command.Longitude,
            Description = NormalizeOptional(command.Description),
            Status = ZoneStatus.Active
        };

        dbContext.Zones.Add(zone);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ZoneSettings.AddRange(new[]
        {
            new ZoneSettings { ZoneId = zone.Id, Key = "HighConsumptionThreshold", Value = "100" },
            new ZoneSettings { ZoneId = zone.Id, Key = "LowVoltageThresholdVolts", Value = "200" },
            new ZoneSettings { ZoneId = zone.Id, Key = "HighVoltageThresholdVolts", Value = "250" },
            new ZoneSettings { ZoneId = zone.Id, Key = "AlertNotificationsEnabled", Value = "true" },
            new ZoneSettings { ZoneId = zone.Id, Key = "EmailNotificationsEnabled", Value = "true" },
            new ZoneSettings { ZoneId = zone.Id, Key = "SmsNotificationsEnabled", Value = "false" },
            new ZoneSettings { ZoneId = zone.Id, Key = "InAppNotificationsEnabled", Value = "true" },
            new ZoneSettings { ZoneId = zone.Id, Key = "DefaultTariffCategory", Value = TariffCategory.Residential.ToString() }
        });
        await dbContext.SaveChangesAsync(cancellationToken);

        PreparedAccountSetupInvite? invitation = null;
        if (command.Admin is not null)
        {
            var adminEmail = User.NormalizeEmail(command.Admin.Email);
            var identityAdmin = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = adminEmail,
                Email = adminEmail,
                PhoneNumber = command.Admin.PhoneNumber?.Trim(),
                FullName = command.Admin.FullName.Trim(),
                ZoneId = zone.Id,
                IsActive = true,
                CreatedAtUtc = timeProvider.GetUtcNow(),
                LockoutEnabled = true
            };

            var createResult = await userManager.CreateAsync(identityAdmin);
            if (!createResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return IdentityFailure(createResult);
            }

            if (!await roleManager.RoleExistsAsync("ZoneAdmin"))
                throw new InvalidOperationException("The Identity role 'ZoneAdmin' has not been seeded.");

            var roleResult = await userManager.AddToRoleAsync(identityAdmin, "ZoneAdmin");
            if (!roleResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return IdentityFailure(roleResult);
            }

            zone.AdminUserId = identityAdmin.Id;
            await dbContext.SaveChangesAsync(cancellationToken);
            invitation = await passwordWorkflowService.PrepareAccountSetupInviteAsync(
                identityAdmin.Id,
                await ResolveActorNameAsync(actorId),
                cancellationToken);
            dbContext.AuditLogs.Add(new AuditLog
            {
                UserId = actorId,
                Action = "User.Created",
                Resource = $"User:{identityAdmin.Id}",
                Status = AuditLogStatus.Success,
                Timestamp = timeProvider.GetUtcNow()
            });
        }

        dbContext.AuditLogs.Add(CreateAuditLog(actorId, "Zone.Created", zone.Id, AuditLogStatus.Success));
        await dbContext.SaveChangesAsync(cancellationToken);
        var result = await GetZoneDtoAsync(zone.Id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (invitation is not null)
            await passwordWorkflowService.QueueAccountSetupInviteAsync(invitation, cancellationToken);
        return new(ZoneManagementOutcome.Success, result);
    }

    public async Task<ZoneManagementResult<ZoneDto>> UpdateAsync(
        UpdateZoneCommand command,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId is not Guid actorId)
            return new(ZoneManagementOutcome.Failed, Errors: ["The authenticated user could not be identified."]);

        try
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            var zone = await dbContext.Zones.SingleOrDefaultAsync(
                item => item.Id == command.Id,
                cancellationToken);
            if (zone is null)
                return new(ZoneManagementOutcome.NotFound);

            if (zone.Version != command.Version)
            {
                dbContext.AuditLogs.Add(CreateAuditLog(
                    actorId,
                    "Zone.Updated",
                    zone.Id,
                    AuditLogStatus.Failure));
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new(ZoneManagementOutcome.Conflict);
            }

            zone.Name = command.Name.Trim();
            zone.Location = command.Location.Trim();
            zone.Pincode = command.Pincode.Trim();
            zone.Latitude = command.Latitude;
            zone.Longitude = command.Longitude;
            zone.Description = NormalizeOptional(command.Description);
            dbContext.Entry(zone).Property(item => item.Version).OriginalValue = command.Version;
            IncrementTestProviderVersion(zone);

            dbContext.AuditLogs.Add(CreateAuditLog(
                actorId,
                "Zone.Updated",
                zone.Id,
                AuditLogStatus.Success));
            await dbContext.SaveChangesAsync(cancellationToken);
            var result = await GetZoneDtoAsync(zone.Id, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(ZoneManagementOutcome.Success, result);
        }
        catch (DbUpdateConcurrencyException)
        {
            dbContext.ChangeTracker.Clear();
            await RecordAuditOutcomeAsync(
                actorId,
                "Zone.Updated",
                command.Id,
                AuditLogStatus.Failure,
                cancellationToken);
            return new(ZoneManagementOutcome.Conflict);
        }
    }

    public async Task<ZoneManagementResult<ZoneStatusChangeDto>> ChangeStatusAsync(
        ChangeZoneStatusCommand command,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId is not Guid actorId)
            return new(ZoneManagementOutcome.Failed, Errors: ["The authenticated user could not be identified."]);

        var refreshPreview = false;
        try
        {
            await using (var transaction = await dbContext.Database.BeginTransactionAsync(
                             IsolationLevel.Serializable,
                             cancellationToken))
            {
                var zone = await dbContext.Zones.SingleOrDefaultAsync(
                    item => item.Id == command.Id,
                    cancellationToken);
                if (zone is null)
                    return new(ZoneManagementOutcome.NotFound);

                if (zone.Version != command.Version)
                {
                    dbContext.AuditLogs.Add(CreateAuditLog(
                        actorId,
                        command.Status == ZoneStatus.Active ? "Zone.Activated" : "Zone.Deactivated",
                        zone.Id,
                        AuditLogStatus.Failure));
                    await dbContext.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    return new(ZoneManagementOutcome.Conflict);
                }

                if (command.Status == ZoneStatus.Active)
                {
                    var changed = zone.Status != ZoneStatus.Active;
                    if (changed)
                    {
                        zone.Status = ZoneStatus.Active;
                        dbContext.Entry(zone).Property(item => item.Version).OriginalValue = command.Version;
                        IncrementTestProviderVersion(zone);
                        dbContext.AuditLogs.Add(CreateAuditLog(
                            actorId,
                            "Zone.Activated",
                            zone.Id,
                            AuditLogStatus.Success));
                        await dbContext.SaveChangesAsync(cancellationToken);
                    }

                    var activeZone = await GetZoneDtoAsync(zone.Id, cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    return new(
                        ZoneManagementOutcome.Success,
                        new ZoneStatusChangeDto(activeZone, 0, false, changed));
                }

                if (command.Status != ZoneStatus.Inactive)
                    return new(ZoneManagementOutcome.Failed, Errors: ["The requested zone status is invalid."]);

                var activeMeterCount = await dbContext.Meters
                    .CountAsync(
                        meter => meter.ZoneId == zone.Id && meter.Status == MeterStatus.Active,
                        cancellationToken);
                if (zone.Status == ZoneStatus.Inactive && activeMeterCount == 0)
                {
                    var unchangedZone = await GetZoneDtoAsync(zone.Id, cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    return new(
                        ZoneManagementOutcome.Success,
                        new ZoneStatusChangeDto(unchangedZone, 0, false, false));
                }

                if (!command.ConfirmDeactivation
                    || command.ExpectedAffectedMeters != activeMeterCount)
                {
                    if (command.ConfirmDeactivation)
                    {
                        dbContext.AuditLogs.Add(CreateAuditLog(
                            actorId,
                            "Zone.Deactivated",
                            zone.Id,
                            AuditLogStatus.Failure));
                        await dbContext.SaveChangesAsync(cancellationToken);
                    }

                    var previewZone = await GetZoneDtoAsync(zone.Id, cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    return new(
                        ZoneManagementOutcome.ConfirmationRequired,
                        new ZoneStatusChangeDto(previewZone, activeMeterCount, true, false));
                }

                var affectedMeters = await dbContext.Meters
                    .Where(meter => meter.ZoneId == zone.Id && meter.Status == MeterStatus.Active)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(meter => meter.Status, MeterStatus.Inactive),
                        cancellationToken);
                if (affectedMeters != command.ExpectedAffectedMeters)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    refreshPreview = true;
                }
                else
                {
                    zone.Status = ZoneStatus.Inactive;
                    dbContext.Entry(zone).Property(item => item.Version).OriginalValue = command.Version;
                    IncrementTestProviderVersion(zone);
                    dbContext.AuditLogs.Add(CreateAuditLog(
                        actorId,
                        "Zone.Deactivated",
                        zone.Id,
                        AuditLogStatus.Success));
                    await dbContext.SaveChangesAsync(cancellationToken);
                    var inactiveZone = await GetZoneDtoAsync(zone.Id, cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    return new(
                        ZoneManagementOutcome.Success,
                        new ZoneStatusChangeDto(inactiveZone, affectedMeters, false, true));
                }
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            dbContext.ChangeTracker.Clear();
            await RecordAuditOutcomeAsync(
                actorId,
                command.Status == ZoneStatus.Active ? "Zone.Activated" : "Zone.Deactivated",
                command.Id,
                AuditLogStatus.Failure,
                cancellationToken);
            return new(ZoneManagementOutcome.Conflict);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.SerializationFailure)
        {
            dbContext.ChangeTracker.Clear();
            await RecordAuditOutcomeAsync(
                actorId,
                command.Status == ZoneStatus.Active ? "Zone.Activated" : "Zone.Deactivated",
                command.Id,
                AuditLogStatus.Failure,
                cancellationToken);
            return new(ZoneManagementOutcome.Conflict);
        }

        if (refreshPreview)
        {
            var zone = await dbContext.Zones
                .AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == command.Id, cancellationToken);
            if (zone is null)
                return new(ZoneManagementOutcome.NotFound);

            var activeMeterCount = await dbContext.Meters
                .CountAsync(
                    meter => meter.ZoneId == zone.Id && meter.Status == MeterStatus.Active,
                    cancellationToken);
            var latestZone = await GetZoneDtoAsync(zone.Id, cancellationToken);
            await RecordAuditOutcomeAsync(
                actorId,
                "Zone.Deactivated",
                zone.Id,
                AuditLogStatus.Failure,
                cancellationToken);
            return new(
                ZoneManagementOutcome.ConfirmationRequired,
                new ZoneStatusChangeDto(latestZone, activeMeterCount, true, false));
        }

        return new(ZoneManagementOutcome.Failed, Errors: ["The zone status could not be changed."]);
    }

    private async Task<ZoneDto> GetZoneDtoAsync(Guid id, CancellationToken cancellationToken) =>
        await dbContext.Zones
            .AsNoTracking()
            .Where(zone => zone.Id == id)
            .Select(zone => new ZoneDto(
                zone.Id,
                zone.Name,
                zone.Location,
                zone.Pincode,
                zone.Latitude,
                zone.Longitude,
                zone.Description,
                dbContext.Users.Where(user => user.Id == zone.AdminUserId)
                    .Select(user => user.FullName).FirstOrDefault(),
                zone.Meters.Count(),
                zone.Status,
                zone.Version,
                zone.AdminUserId))
            .SingleAsync(cancellationToken);

    private async Task<string> ResolveActorNameAsync(Guid actorId)
    {
        var actor = await userManager.FindByIdAsync(actorId.ToString());
        return actor?.FullName is { Length: > 0 } name ? name : actor?.Email ?? "an MDMS administrator";
    }

    private void IncrementTestProviderVersion(Zone zone)
    {
        if (!dbContext.Database.IsNpgsql())
            zone.Version++;
    }

    private AuditLog CreateAuditLog(
        Guid actorId,
        string action,
        Guid zoneId,
        AuditLogStatus status) =>
        new()
        {
            UserId = actorId,
            Action = action,
            Resource = $"Zone/{zoneId}",
            Status = status,
            Timestamp = timeProvider.GetUtcNow()
        };

    private async Task RecordAuditOutcomeAsync(
        Guid actorId,
        string action,
        Guid zoneId,
        AuditLogStatus status,
        CancellationToken cancellationToken)
    {
        dbContext.AuditLogs.Add(CreateAuditLog(actorId, action, zoneId, status));
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static ZoneManagementResult<ZoneDto> IdentityFailure(IdentityResult result)
    {
        var hasDuplicate = result.Errors.Any(error =>
            error.Code is "DuplicateEmail" or "DuplicateUserName");
        return new(
            hasDuplicate ? ZoneManagementOutcome.InvalidAdmin : ZoneManagementOutcome.Failed,
            Errors: hasDuplicate
                ? ["An account with this email address already exists."]
                : result.Errors.Select(error => error.Description).ToArray());
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
