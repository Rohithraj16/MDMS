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

    public async Task<BulkDeactivateUsersResult> BulkDeactivateAsync(
        BulkDeactivateUsersRequest request,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.Role is not (Role.ZoneAdmin or Role.Enterprise) || currentUser.UserId is not Guid actorId)
        {
            throw new InvalidPagedQueryException("role", "Only ZoneAdmin or Enterprise users can deactivate accounts.");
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
        var deactivatedCount = 0;
        var alreadyDeactivatedCount = 0;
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

            if (target.Id == actorId)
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
                    "Zone admins can only deactivate end users in their assigned zone."));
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

            if (!target.IsActive)
            {
                alreadyDeactivatedCount++;
                results.Add(new BulkDeactivateUserItemResult(
                    target.Id,
                    target.Email,
                    "AlreadyDeactivated",
                    false,
                    "User is already deactivated."));
                continue;
            }

            target.IsActive = false;
            target.DeactivatedAt ??= now;
            if (identityTargets.TryGetValue(target.Id, out var identityTarget))
            {
                identityTarget.IsActive = false;
                identityTarget.DeactivatedAtUtc ??= now;
                identityTarget.SecurityStamp = Guid.NewGuid().ToString("N");
            }
            deactivatedCount++;

            dbContext.AuditLogs.Add(new AuditLog
            {
                UserId = actorId,
                Action = "BulkDeactivated",
                Resource = $"User:{target.Email}",
                Status = AuditLogStatus.Success,
                Timestamp = now
            });

            results.Add(new BulkDeactivateUserItemResult(
                target.Id,
                target.Email,
                "Deactivated",
                true,
                "User deactivated."));
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new BulkDeactivateUsersResult(
            distinctIds.Count,
            deactivatedCount,
            alreadyDeactivatedCount,
            failedCount,
            results);
    }
}
