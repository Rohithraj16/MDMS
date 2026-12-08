using MDMS.Application.Access;
using MDMS.Application.Common;
using MDMS.Application.Users;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Users;

public sealed class UserBulkService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : IUserBulkService
{
    private const int MaxBatchSize = 200;

    public Task<BulkDeactivateUsersResult> BulkDeactivateAsync(
        BulkDeactivateUsersRequest request,
        CancellationToken cancellationToken = default) =>
        BulkChangeStatusAsync(request, activate: false, cancellationToken);

    public Task<BulkDeactivateUsersResult> BulkActivateAsync(
        BulkDeactivateUsersRequest request,
        CancellationToken cancellationToken = default) =>
        BulkChangeStatusAsync(request, activate: true, cancellationToken);

    public async Task<UserStatusMutationResult> UpdateStatusAsync(
        Guid userId,
        UserStatus targetStatus,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.Role is not (Role.ZoneAdmin or Role.Enterprise) || currentUser.UserId is not Guid actorId)
        {
            return new UserStatusMutationResult(
                UserStatusMutationOutcome.Forbidden,
                Error: "Only ZoneAdmin or Enterprise users can manage user status.");
        }

        if (!Enum.IsDefined(targetStatus))
        {
            return new UserStatusMutationResult(
                UserStatusMutationOutcome.ValidationError,
                Error: "The requested user status is invalid.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var target = await dbContext.DomainUsers
            .Include(user => user.Zone)
            .SingleOrDefaultAsync(user => user.Id == userId, cancellationToken);
        if (target is null)
        {
            return new UserStatusMutationResult(
                UserStatusMutationOutcome.NotFound,
                Error: $"No user exists with id '{userId}'.");
        }

        var now = timeProvider.GetUtcNow();
        if (target.Id == actorId && targetStatus == UserStatus.Inactive)
        {
            dbContext.AuditLogs.Add(new AuditLog
            {
                UserId = actorId,
                Action = "UserDeactivateDenied",
                Resource = $"User:{target.Email}",
                Status = AuditLogStatus.Failure,
                Timestamp = now
            });
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new UserStatusMutationResult(
                UserStatusMutationOutcome.ValidationError,
                Error: "You cannot deactivate your own account.");
        }

        if (currentUser.Role == Role.ZoneAdmin &&
            (target.Role != Role.EndUser || !currentUser.ZoneId.HasValue || target.ZoneId != currentUser.ZoneId.Value))
        {
            dbContext.AuditLogs.Add(new AuditLog
            {
                UserId = actorId,
                Action = targetStatus == UserStatus.Active ? "UserActivateDenied" : "UserDeactivateDenied",
                Resource = $"User:{target.Email}",
                Status = AuditLogStatus.Failure,
                Timestamp = now
            });
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new UserStatusMutationResult(
                UserStatusMutationOutcome.Forbidden,
                Error: "Zone admins can only manage end users in their assigned zone.");
        }

        var identityTarget = await dbContext.Users
            .SingleOrDefaultAsync(user => user.Id == userId, cancellationToken);

        var shouldActivate = targetStatus == UserStatus.Active;
        if (target.IsActive != shouldActivate)
        {
            ApplyAccountStatus(target, identityTarget, activate: shouldActivate, now);
            dbContext.AuditLogs.Add(new AuditLog
            {
                UserId = actorId,
                Action = shouldActivate ? "UserActivated" : "UserDeactivated",
                Resource = $"User:{target.Email}",
                Status = AuditLogStatus.Success,
                Timestamp = now
            });
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        return new UserStatusMutationResult(
            UserStatusMutationOutcome.Success,
            new UserListItemDto(
                target.Id,
                target.Name,
                target.Email,
                target.Role,
                target.Zone?.Name,
                target.IsActive ? UserStatus.Active : UserStatus.Inactive,
                target.IsActive && identityTarget is { PasswordHash: null }));
    }

    private async Task<BulkDeactivateUsersResult> BulkChangeStatusAsync(
        BulkDeactivateUsersRequest request,
        bool activate,
        CancellationToken cancellationToken)
    {
        var verb = activate ? "activate" : "deactivate";
        if (currentUser.Role is not (Role.ZoneAdmin or Role.Enterprise) || currentUser.UserId is not Guid actorId)
        {
            throw new InvalidPagedQueryException("role", $"Only ZoneAdmin or Enterprise users can {verb} accounts.");
        }

        if (request.UserIds is null || request.UserIds.Count == 0)
        {
            throw new InvalidPagedQueryException("userIds", "At least one userId must be selected.");
        }

        var distinctIds = request.UserIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (distinctIds.Count == 0)
        {
            throw new InvalidPagedQueryException("userIds", "At least one valid userId must be selected.");
        }

        if (distinctIds.Count > MaxBatchSize)
        {
            throw new InvalidPagedQueryException("userIds", $"Cannot process more than {MaxBatchSize} users in a single request.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var targets = await dbContext.DomainUsers
            .Where(user => distinctIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, cancellationToken);
        var identityTargets = await dbContext.Users
            .Where(user => distinctIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, cancellationToken);

        var now = timeProvider.GetUtcNow();
        var results = new List<BulkDeactivateUserItemResult>(distinctIds.Count);
        var updatedCount = 0;
        var unchangedCount = 0;
        var failedCount = 0;

        foreach (var targetId in distinctIds)
        {
            if (!targets.TryGetValue(targetId, out var target))
            {
                failedCount++;
                results.Add(new BulkDeactivateUserItemResult(
                    targetId,
                    null,
                    "NotFound",
                    false,
                    "User was not found."));
                continue;
            }

            if (target.Id == actorId && !activate)
            {
                failedCount++;
                results.Add(new BulkDeactivateUserItemResult(
                    target.Id,
                    target.Email,
                    "Forbidden",
                    false,
                    "You cannot deactivate your own account."));
                dbContext.AuditLogs.Add(new AuditLog
                {
                    UserId = actorId,
                    Action = "BulkDeactivateDenied",
                    Resource = $"User:{target.Email}",
                    Status = AuditLogStatus.Failure,
                    Timestamp = now
                });
                continue;
            }

            if (currentUser.Role == Role.ZoneAdmin &&
                (target.Role != Role.EndUser || !currentUser.ZoneId.HasValue || target.ZoneId != currentUser.ZoneId.Value))
            {
                failedCount++;
                results.Add(new BulkDeactivateUserItemResult(
                    target.Id,
                    target.Email,
                    "Forbidden",
                    false,
                    $"Zone admins can only {verb} end users in their assigned zone."));
                dbContext.AuditLogs.Add(new AuditLog
                {
                    UserId = actorId,
                    Action = activate ? "BulkActivateDenied" : "BulkDeactivateDenied",
                    Resource = $"User:{target.Email}",
                    Status = AuditLogStatus.Failure,
                    Timestamp = now
                });
                continue;
            }

            if (target.IsActive == activate)
            {
                unchangedCount++;
                results.Add(new BulkDeactivateUserItemResult(
                    target.Id,
                    target.Email,
                    activate ? "AlreadyActive" : "AlreadyDeactivated",
                    false,
                    activate ? "User is already active." : "User is already deactivated."));
                continue;
            }

            identityTargets.TryGetValue(target.Id, out var identityTarget);
            ApplyAccountStatus(target, identityTarget, activate, now);
            updatedCount++;

            dbContext.AuditLogs.Add(new AuditLog
            {
                UserId = actorId,
                Action = activate ? "BulkActivated" : "BulkDeactivated",
                Resource = $"User:{target.Email}",
                Status = AuditLogStatus.Success,
                Timestamp = now
            });

            results.Add(new BulkDeactivateUserItemResult(
                target.Id,
                target.Email,
                activate ? "Activated" : "Deactivated",
                true,
                activate ? "User activated." : "User deactivated."));
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new BulkDeactivateUsersResult(
            distinctIds.Count,
            updatedCount,
            unchangedCount,
            failedCount,
            results);
    }

    private static void ApplyAccountStatus(
        User target,
        ApplicationUser? identityTarget,
        bool activate,
        DateTimeOffset now)
    {
        if (activate)
        {
            target.IsActive = true;
            target.DeactivatedAt = null;
            if (identityTarget is not null)
            {
                identityTarget.IsActive = true;
                identityTarget.DeactivatedAtUtc = null;
                identityTarget.LockoutEnd = null;
                identityTarget.AccessFailedCount = 0;
                identityTarget.SecurityStamp = Guid.NewGuid().ToString("N");
            }
        }
        else
        {
            target.IsActive = false;
            target.DeactivatedAt ??= now;
            if (identityTarget is not null)
            {
                identityTarget.IsActive = false;
                identityTarget.DeactivatedAtUtc ??= now;
                identityTarget.SecurityStamp = Guid.NewGuid().ToString("N");
            }
        }
    }
}
