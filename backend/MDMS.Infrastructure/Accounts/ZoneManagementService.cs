using System.Security.Cryptography;
using System.Data;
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

        if (command.Admin is not null)
        {
            var adminEmail = User.NormalizeEmail(command.Admin.Email);
            if (await dbContext.DomainUsers.AnyAsync(
                    user => user.Email == adminEmail,
                    cancellationToken))
            {
                dbContext.AuditLogs.Add(CreateAuditLog(
                    actorId,
                    "Zone.Created",
                    zone.Id,
                    AuditLogStatus.Failure));
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new(
                    ZoneManagementOutcome.InvalidAdmin,
                    Errors: ["An account with this email address already exists."]);
            }

            var adminPassword = string.IsNullOrWhiteSpace(command.Admin.Password)
                ? null
                : command.Admin.Password;
            var domainAdmin = new User
            {
                Name = command.Admin.FullName.Trim(),
                Email = adminEmail,
                PasswordHash = adminPassword is not null
                    ? BCrypt.Net.BCrypt.HashPassword(adminPassword)
                    : CreateLegacyPasswordHash(),
                Phone = command.Admin.PhoneNumber?.Trim() ?? string.Empty,
                Role = Role.ZoneAdmin,
                IsActive = true,
                CreatedAt = timeProvider.GetUtcNow()
            };
            dbContext.DomainUsers.Add(domainAdmin);
            await dbContext.SaveChangesAsync(cancellationToken);

            zone.AdminUser = domainAdmin;
            zone.AdminUserId = domainAdmin.Id;
        }

        dbContext.Zones.Add(zone);
        await dbContext.SaveChangesAsync(cancellationToken);

        if (command.Admin is not null)
        {
            var adminEmail = User.NormalizeEmail(command.Admin.Email);
            var identityAdmin = new ApplicationUser
            {
                Id = zone.AdminUserId!.Value,
                UserName = adminEmail,
                Email = adminEmail,
                PhoneNumber = command.Admin.PhoneNumber?.Trim(),
                FullName = command.Admin.FullName.Trim(),
                ZoneId = zone.Id,
                IsActive = true,
                CreatedAtUtc = timeProvider.GetUtcNow(),
                LockoutEnabled = true
            };

            var createResult = string.IsNullOrWhiteSpace(command.Admin.Password)
                ? await userManager.CreateAsync(identityAdmin)
                : await userManager.CreateAsync(identityAdmin, command.Admin.Password);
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

            var domainAdmin = zone.AdminUser!;
            domainAdmin.ZoneId = zone.Id;
            await dbContext.SaveChangesAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(command.Admin.Password))
                await passwordWorkflowService.SendAccountSetupLinkAsync(identityAdmin.Id, cancellationToken);
        }

        dbContext.AuditLogs.Add(CreateAuditLog(actorId, "Zone.Created", zone.Id, AuditLogStatus.Success));
        await dbContext.SaveChangesAsync(cancellationToken);
        var result = await GetZoneDtoAsync(zone.Id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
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

    public async Task<ZoneManagementResult<ZoneDto>> AssignAdminAsync(
        AssignZoneAdminCommand command,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId is not Guid actorId)
            return new(ZoneManagementOutcome.Failed, Errors: ["The authenticated user could not be identified."]);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var zone = await dbContext.Zones.SingleOrDefaultAsync(item => item.Id == command.ZoneId, cancellationToken);
        if (zone is null)
            return new(ZoneManagementOutcome.NotFound);

        if (zone.Version != command.Version)
        {
            dbContext.AuditLogs.Add(CreateAuditLog(actorId, "Zone.AdminAssigned", zone.Id, AuditLogStatus.Failure));
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(ZoneManagementOutcome.Conflict);
        }

        User? assignedAdmin;
        Guid? setupUserId = null;
        if (command.ExistingAdminUserId is Guid existingId && existingId != Guid.Empty)
        {
            assignedAdmin = await dbContext.DomainUsers.SingleOrDefaultAsync(u => u.Id == existingId, cancellationToken);
            if (assignedAdmin is null || !assignedAdmin.IsActive || assignedAdmin.Role != Role.ZoneAdmin)
            {
                return new(
                    ZoneManagementOutcome.InvalidAdmin,
                    Errors: ["Select an active Zone Admin account to assign to this zone."]);
            }

            if (assignedAdmin.ZoneId.HasValue && assignedAdmin.ZoneId.Value != zone.Id)
            {
                var previousZone = await dbContext.Zones
                    .SingleOrDefaultAsync(z => z.Id == assignedAdmin.ZoneId.Value && z.AdminUserId == assignedAdmin.Id, cancellationToken);
                if (previousZone is not null)
                {
                    previousZone.AdminUserId = null;
                    IncrementTestProviderVersion(previousZone);
                }
            }

            assignedAdmin.ZoneId = zone.Id;
            var identityExisting = await userManager.FindByIdAsync(assignedAdmin.Id.ToString());
            if (identityExisting is not null)
            {
                identityExisting.ZoneId = zone.Id;
                var updateResult = await userManager.UpdateAsync(identityExisting);
                if (!updateResult.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return IdentityFailure(updateResult);
                }
            }
        }
        else if (command.NewAdmin is not null)
        {
            var adminEmail = User.NormalizeEmail(command.NewAdmin.Email);
            var upperEmail = adminEmail.ToUpperInvariant();
            if (await dbContext.DomainUsers.AnyAsync(u => u.Email == adminEmail, cancellationToken)
                || await dbContext.Users.AnyAsync(u => u.NormalizedEmail == upperEmail || u.NormalizedUserName == upperEmail, cancellationToken))
            {
                return new(
                    ZoneManagementOutcome.InvalidAdmin,
                    Errors: ["An account with this email address already exists."]);
            }

            var adminPassword = string.IsNullOrWhiteSpace(command.NewAdmin.Password)
                ? null
                : command.NewAdmin.Password;
            assignedAdmin = new User
            {
                Name = command.NewAdmin.FullName.Trim(),
                Email = adminEmail,
                PasswordHash = adminPassword is not null
                    ? BCrypt.Net.BCrypt.HashPassword(adminPassword)
                    : CreateLegacyPasswordHash(),
                Phone = command.NewAdmin.PhoneNumber?.Trim() ?? string.Empty,
                Role = Role.ZoneAdmin,
                ZoneId = zone.Id,
                IsActive = true,
                CreatedAt = timeProvider.GetUtcNow()
            };
            dbContext.DomainUsers.Add(assignedAdmin);
            await dbContext.SaveChangesAsync(cancellationToken);

            var identityAdmin = new ApplicationUser
            {
                Id = assignedAdmin.Id,
                UserName = adminEmail,
                Email = adminEmail,
                PhoneNumber = assignedAdmin.Phone,
                FullName = assignedAdmin.Name,
                ZoneId = zone.Id,
                IsActive = true,
                CreatedAtUtc = timeProvider.GetUtcNow(),
                LockoutEnabled = true
            };
            var createResult = adminPassword is null
                ? await userManager.CreateAsync(identityAdmin)
                : await userManager.CreateAsync(identityAdmin, adminPassword);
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
            if (adminPassword is null)
                setupUserId = identityAdmin.Id;
        }
        else
        {
            return new(ZoneManagementOutcome.InvalidAdmin, Errors: ["Choose an existing Zone Admin or provide new Zone Admin details."]);
        }

        zone.AdminUserId = assignedAdmin.Id;
        dbContext.Entry(zone).Property(item => item.Version).OriginalValue = command.Version;
        IncrementTestProviderVersion(zone);
        dbContext.AuditLogs.Add(CreateAuditLog(actorId, "Zone.AdminAssigned", zone.Id, AuditLogStatus.Success));

        await dbContext.SaveChangesAsync(cancellationToken);
        var dto = await GetZoneDtoAsync(zone.Id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        if (setupUserId.HasValue)
        {
            try
            {
                await passwordWorkflowService.SendAccountSetupLinkAsync(setupUserId.Value, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // Zone admin assignment already persisted; optional email delivery may not be configured locally.
            }
        }
        return new(ZoneManagementOutcome.Success, dto);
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
                zone.AdminUser == null ? null : zone.AdminUser.Name,
                zone.Meters.Count(),
                zone.Status,
                zone.Version,
                zone.AdminUserId))
            .SingleAsync(cancellationToken);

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

    private static string CreateLegacyPasswordHash() =>
        BCrypt.Net.BCrypt.HashPassword(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
