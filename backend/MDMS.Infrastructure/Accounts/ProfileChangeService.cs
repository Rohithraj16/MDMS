using System.ComponentModel.DataAnnotations;
using MDMS.Application.Access;
using MDMS.Application.Accounts;
using MDMS.Application.Common;
using MDMS.Application.Notifications;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Accounts;

public sealed class ProfileChangeService(
    ApplicationDbContext dbContext,
    IAccountService accountService,
    ICurrentUser currentUser,
    INotificationEventPublisher notificationPublisher,
    TimeProvider timeProvider) : IProfileChangeService
{
    public async Task<ProfileSubmitResult> SubmitAsync(
        Guid userId,
        SubmitProfileChangeCommand command,
        CancellationToken cancellationToken = default)
    {
        var trimmedName = (command.Name ?? string.Empty).Trim();
        var normalizedEmail = User.NormalizeEmail(command.Email ?? string.Empty);
        var trimmedPhone = (command.Phone ?? string.Empty).Trim();
        var trimmedReason = string.IsNullOrWhiteSpace(command.Reason) ? null : command.Reason.Trim();

        if (trimmedName.Length is < 1 or > 200)
            return new ProfileSubmitResult(ProfileSubmitOutcome.ValidationError, Message: "Full name must be between 1 and 200 characters.");
        if (normalizedEmail.Length is < 3 or > 320 || !new EmailAddressAttribute().IsValid(normalizedEmail))
            return new ProfileSubmitResult(ProfileSubmitOutcome.ValidationError, Message: "Enter a valid email address.");
        if (trimmedPhone.Length is < 6 or > 32)
            return new ProfileSubmitResult(ProfileSubmitOutcome.ValidationError, Message: "Phone number must be between 6 and 32 characters.");

        var user = await dbContext.DomainUsers
            .Include(u => u.Zone)
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
            return new ProfileSubmitResult(ProfileSubmitOutcome.UserNotFound, Message: "The account could not be found.");
        if (!user.IsActive)
            return new ProfileSubmitResult(ProfileSubmitOutcome.InactiveUser, Message: "This account has been deactivated.");

        if (user.Role == Role.Enterprise)
        {
            var direct = await accountService.UpdateProfileAsync(userId, trimmedName, normalizedEmail, trimmedPhone, cancellationToken);
            return direct.Code switch
            {
                AccountOperationCode.Success => new ProfileSubmitResult(
                    ProfileSubmitOutcome.SuccessImmediate,
                    direct.Profile,
                    Message: "Profile updated successfully."),
                AccountOperationCode.EmailAlreadyInUse => new ProfileSubmitResult(
                    ProfileSubmitOutcome.EmailAlreadyInUse,
                    Message: "That email address is already associated with another account."),
                AccountOperationCode.InactiveUser => new ProfileSubmitResult(
                    ProfileSubmitOutcome.InactiveUser,
                    Message: "This account has been deactivated."),
                _ => new ProfileSubmitResult(ProfileSubmitOutcome.UserNotFound, Message: "The account could not be found.")
            };
        }

        if (string.Equals(user.Name, trimmedName, StringComparison.Ordinal)
            && string.Equals(user.Email, normalizedEmail, StringComparison.OrdinalIgnoreCase)
            && string.Equals(user.Phone, trimmedPhone, StringComparison.Ordinal))
        {
            return new ProfileSubmitResult(
                ProfileSubmitOutcome.NoChanges,
                new ProfileDetails(user.Id, user.Name, user.Email, user.Phone),
                Message: "No profile changes were detected.");
        }

        var hasPending = await dbContext.ProfileChangeRequests.AsNoTracking()
            .AnyAsync(r => r.UserId == userId && r.Status == ProfileChangeStatus.Pending, cancellationToken);
        if (hasPending)
        {
            return new ProfileSubmitResult(
                ProfileSubmitOutcome.DuplicatePending,
                new ProfileDetails(user.Id, user.Name, user.Email, user.Phone),
                Message: "You already have a pending profile change request awaiting review.");
        }

        var emailInUse = await IsEmailReservedAsync(userId, normalizedEmail, cancellationToken);
        if (emailInUse)
        {
            return new ProfileSubmitResult(
                ProfileSubmitOutcome.EmailAlreadyInUse,
                Message: "That email address is already in use or reserved by another pending request.");
        }

        var now = timeProvider.GetUtcNow();
        var request = new ProfileChangeRequest
        {
            UserId = user.Id,
            RequesterRole = user.Role,
            ZoneId = user.ZoneId,
            CurrentName = user.Name,
            CurrentEmail = user.Email,
            CurrentPhone = user.Phone,
            RequestedName = trimmedName,
            RequestedEmail = normalizedEmail,
            RequestedPhone = trimmedPhone,
            Reason = trimmedReason,
            Status = ProfileChangeStatus.Pending,
            CreatedAt = now
        };

        dbContext.ProfileChangeRequests.Add(request);
        dbContext.AuditLogs.Add(new AuditLog
        {
            UserId = user.Id,
            Action = "ProfileChangeRequested",
            Resource = $"ProfileChangeRequest:{request.Id};Role:{user.Role}",
            Status = AuditLogStatus.Success,
            Timestamp = now
        });

        await NotifyApproversAsync(user, request, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        var dto = await ProjectByIdAsync(request.Id, cancellationToken);
        return new ProfileSubmitResult(
            ProfileSubmitOutcome.PendingApproval,
            new ProfileDetails(user.Id, user.Name, user.Email, user.Phone),
            dto,
            "Profile change request submitted for administrator approval.");
    }

    public async Task<IReadOnlyList<ProfileChangeRequestDto>> GetMyRequestsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await ProjectQuery(
                dbContext.ProfileChangeRequests
                    .AsNoTracking()
                    .Where(r => r.UserId == userId)
                    .OrderByDescending(r => r.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<PagedResult<ProfileChangeRequestDto>> GetApprovalsAsync(
        ProfileChangeStatus? status,
        Guid? zoneId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default,
        bool historyOnly = false)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = ApplyScope(dbContext.ProfileChangeRequests.AsNoTracking());
        if (historyOnly)
            query = query.Where(r => r.Status != ProfileChangeStatus.Pending);
        if (status.HasValue && Enum.IsDefined(status.Value))
            query = query.Where(r => r.Status == status.Value);
        if (zoneId.HasValue)
            query = query.Where(r => r.ZoneId == zoneId.Value);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLowerInvariant();
            query = query.Where(r =>
                r.CurrentName.ToLower().Contains(s) ||
                r.CurrentEmail.ToLower().Contains(s) ||
                r.RequestedName.ToLower().Contains(s) ||
                r.RequestedEmail.ToLower().Contains(s));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var ordered = query
            .OrderBy(r => r.Status == ProfileChangeStatus.Pending ? 0 : 1)
            .ThenByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize);

        var items = await ProjectQuery(ordered)
            .ToListAsync(cancellationToken);

        return new PagedResult<ProfileChangeRequestDto>(items, totalCount, page, pageSize);
    }

    public async Task<ApprovalSummaryDto> GetSummaryAsync(
        Guid? zoneId = null,
        CancellationToken cancellationToken = default)
    {
        var query = ApplyScope(dbContext.ProfileChangeRequests.AsNoTracking());
        if (zoneId.HasValue)
            query = query.Where(r => r.ZoneId == zoneId.Value);

        var counts = await query
            .GroupBy(r => r.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return new ApprovalSummaryDto(
            counts.FirstOrDefault(c => c.Status == ProfileChangeStatus.Pending)?.Count ?? 0,
            counts.FirstOrDefault(c => c.Status == ProfileChangeStatus.Approved)?.Count ?? 0,
            counts.FirstOrDefault(c => c.Status == ProfileChangeStatus.Rejected)?.Count ?? 0);
    }

    public async Task<ApprovalReviewResult> ApproveAsync(
        Guid requestId,
        string? note = null,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId is not Guid actorId || currentUser.Role is not (Role.Enterprise or Role.ZoneAdmin))
            return new ApprovalReviewResult(ApprovalReviewOutcome.Forbidden, Error: "Administrator access is required.");

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var request = await dbContext.ProfileChangeRequests
            .SingleOrDefaultAsync(r => r.Id == requestId, cancellationToken);
        if (request is null)
            return new ApprovalReviewResult(ApprovalReviewOutcome.NotFound, Error: "The profile change request was not found.");

        if (!CanReview(request, actorId))
        {
            await RecordDeniedReviewAsync(actorId, "ProfileChangeApproveDenied", requestId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new ApprovalReviewResult(ApprovalReviewOutcome.Forbidden, Error: "You are not authorized to approve this request.");
        }

        if (request.Status != ProfileChangeStatus.Pending)
            return new ApprovalReviewResult(ApprovalReviewOutcome.InvalidState, Error: "This request has already been reviewed.");

        var emailInUse = await IsEmailReservedAsync(request.UserId, request.RequestedEmail, cancellationToken, excludeRequestId: request.Id);
        if (emailInUse)
            return new ApprovalReviewResult(ApprovalReviewOutcome.EmailAlreadyInUse, Error: "The requested email is already used by another account.");

        var updateResult = await accountService.UpdateProfileAsync(
            request.UserId,
            request.RequestedName,
            request.RequestedEmail,
            request.RequestedPhone,
            cancellationToken);
        if (updateResult.Code == AccountOperationCode.EmailAlreadyInUse)
            return new ApprovalReviewResult(ApprovalReviewOutcome.EmailAlreadyInUse, Error: "The requested email is already used by another account.");
        if (updateResult.Code != AccountOperationCode.Success)
            return new ApprovalReviewResult(ApprovalReviewOutcome.InvalidState, Error: "The requester account is inactive or missing.");

        var now = timeProvider.GetUtcNow();
        request.Status = ProfileChangeStatus.Approved;
        request.ReviewedByUserId = actorId;
        request.ReviewerNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        request.ReviewedAt = now;

        dbContext.AuditLogs.Add(new AuditLog
        {
            UserId = actorId,
            Action = "ProfileChangeApproved",
            Resource = $"ProfileChangeRequest:{request.Id};TargetUser:{request.UserId}",
            Status = AuditLogStatus.Success,
            Timestamp = now
        });

        await notificationPublisher.PublishAsync(
            request.UserId,
            NotificationType.System,
            "Profile change request approved",
            $"Your profile update request ({request.RequestedName}, {request.RequestedEmail}) was approved.",
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ApprovalReviewResult(ApprovalReviewOutcome.Success, await ProjectByIdAsync(request.Id, cancellationToken));
    }

    public async Task<ApprovalReviewResult> RejectAsync(
        Guid requestId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId is not Guid actorId || currentUser.Role is not (Role.Enterprise or Role.ZoneAdmin))
            return new ApprovalReviewResult(ApprovalReviewOutcome.Forbidden, Error: "Administrator access is required.");

        var trimmedReason = (reason ?? string.Empty).Trim();
        if (trimmedReason.Length < 3 || trimmedReason.Length > 500)
            return new ApprovalReviewResult(ApprovalReviewOutcome.ValidationError, Error: "A rejection reason (3–500 characters) is required.");

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var request = await dbContext.ProfileChangeRequests
            .SingleOrDefaultAsync(r => r.Id == requestId, cancellationToken);
        if (request is null)
            return new ApprovalReviewResult(ApprovalReviewOutcome.NotFound, Error: "The profile change request was not found.");

        if (!CanReview(request, actorId))
        {
            await RecordDeniedReviewAsync(actorId, "ProfileChangeRejectDenied", requestId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new ApprovalReviewResult(ApprovalReviewOutcome.Forbidden, Error: "You are not authorized to reject this request.");
        }

        if (request.Status != ProfileChangeStatus.Pending)
            return new ApprovalReviewResult(ApprovalReviewOutcome.InvalidState, Error: "This request has already been reviewed.");

        var now = timeProvider.GetUtcNow();
        request.Status = ProfileChangeStatus.Rejected;
        request.ReviewedByUserId = actorId;
        request.ReviewerNote = trimmedReason;
        request.ReviewedAt = now;

        dbContext.AuditLogs.Add(new AuditLog
        {
            UserId = actorId,
            Action = "ProfileChangeRejected",
            Resource = $"ProfileChangeRequest:{request.Id};TargetUser:{request.UserId};Reason:{trimmedReason}",
            Status = AuditLogStatus.Success,
            Timestamp = now
        });

        await notificationPublisher.PublishAsync(
            request.UserId,
            NotificationType.System,
            "Profile change request rejected",
            $"Your profile update request was rejected. Reason: {trimmedReason}",
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ApprovalReviewResult(ApprovalReviewOutcome.Success, await ProjectByIdAsync(request.Id, cancellationToken));
    }

    private bool CanReview(ProfileChangeRequest request, Guid actorId)
    {
        if (request.UserId == actorId)
            return false;
        if (currentUser.Role == Role.Enterprise)
            return true;
        if (currentUser.Role == Role.ZoneAdmin && currentUser.ZoneId.HasValue)
            return request.RequesterRole == Role.EndUser && request.ZoneId == currentUser.ZoneId.Value;
        return false;
    }

    private IQueryable<ProfileChangeRequest> ApplyScope(IQueryable<ProfileChangeRequest> query)
    {
        if (currentUser.Role == Role.Enterprise)
            return query;
        if (currentUser.Role == Role.ZoneAdmin && currentUser.ZoneId.HasValue)
            return query.Where(r => r.RequesterRole == Role.EndUser && r.ZoneId == currentUser.ZoneId.Value);
        return query.Where(_ => false);
    }

    private async Task<bool> IsEmailReservedAsync(
        Guid requesterUserId,
        string normalizedEmail,
        CancellationToken cancellationToken,
        Guid? excludeRequestId = null)
    {
        var upper = normalizedEmail.ToUpperInvariant();
        if (await dbContext.DomainUsers.AnyAsync(u => u.Id != requesterUserId && u.Email == normalizedEmail, cancellationToken))
            return true;
        if (await dbContext.Users.AnyAsync(u => u.Id != requesterUserId && (u.NormalizedEmail == upper || u.NormalizedUserName == upper), cancellationToken))
            return true;
        return await dbContext.ProfileChangeRequests.AnyAsync(r =>
            r.Status == ProfileChangeStatus.Pending &&
            r.UserId != requesterUserId &&
            (excludeRequestId == null || r.Id != excludeRequestId.Value) &&
            r.RequestedEmail == normalizedEmail,
            cancellationToken);
    }

    private async Task NotifyApproversAsync(User requester, ProfileChangeRequest request, CancellationToken cancellationToken)
    {
        var approverIds = await dbContext.DomainUsers.AsNoTracking()
            .Where(u => u.IsActive && u.Id != requester.Id &&
                (u.Role == Role.Enterprise || (requester.Role == Role.EndUser && requester.ZoneId.HasValue && u.Role == Role.ZoneAdmin && u.ZoneId == requester.ZoneId)))
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);

        foreach (var approverId in approverIds)
        {
            await notificationPublisher.PublishAsync(
                approverId,
                NotificationType.System,
                "New profile change request",
                $"{requester.Name} ({requester.Role}) requested profile changes awaiting review.",
                cancellationToken);
        }
    }

    private async Task RecordDeniedReviewAsync(Guid actorId, string action, Guid requestId, CancellationToken cancellationToken)
    {
        dbContext.AuditLogs.Add(new AuditLog
        {
            UserId = actorId,
            Action = action,
            Resource = $"ProfileChangeRequest:{requestId}",
            Status = AuditLogStatus.Failure,
            Timestamp = timeProvider.GetUtcNow()
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static IQueryable<ProfileChangeRequestDto> ProjectQuery(IQueryable<ProfileChangeRequest> query) =>
        query.Select(r => new ProfileChangeRequestDto(
            r.Id,
            r.UserId,
            r.CurrentName,
            r.CurrentEmail,
            r.RequesterRole,
            r.ZoneId,
            r.Zone != null ? r.Zone.Name : null,
            r.CurrentName,
            r.CurrentEmail,
            r.CurrentPhone,
            r.RequestedName,
            r.RequestedEmail,
            r.RequestedPhone,
            r.Reason,
            r.Status,
            r.ReviewedByUserId,
            r.ReviewedByUser != null ? r.ReviewedByUser.Name : null,
            r.ReviewerNote,
            r.CreatedAt,
            r.ReviewedAt));

    private Task<ProfileChangeRequestDto?> ProjectByIdAsync(Guid id, CancellationToken cancellationToken) =>
        ProjectQuery(dbContext.ProfileChangeRequests.AsNoTracking().Where(r => r.Id == id))
            .SingleOrDefaultAsync(cancellationToken);
}
