using MDMS.Domain.Enums;

namespace MDMS.Application.Accounts;

public sealed record ProfileChangeRequestDto(
    Guid Id,
    Guid UserId,
    string RequesterName,
    string RequesterEmail,
    Role RequesterRole,
    Guid? ZoneId,
    string? ZoneName,
    string CurrentName,
    string CurrentEmail,
    string CurrentPhone,
    string RequestedName,
    string RequestedEmail,
    string RequestedPhone,
    string? Reason,
    ProfileChangeStatus Status,
    Guid? ReviewedByUserId,
    string? ReviewedByName,
    string? ReviewerNote,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReviewedAt);

public sealed record SubmitProfileChangeCommand(
    string Name,
    string Email,
    string Phone,
    string? Reason = null);

public enum ProfileSubmitOutcome
{
    SuccessImmediate,
    PendingApproval,
    NoChanges,
    DuplicatePending,
    EmailAlreadyInUse,
    InactiveUser,
    UserNotFound,
    ValidationError
}

public sealed record ProfileSubmitResult(
    ProfileSubmitOutcome Outcome,
    ProfileDetails? Profile = null,
    ProfileChangeRequestDto? Request = null,
    string? Message = null);

public sealed record ProfileUpdateResponseDto(
    Guid Id,
    string Name,
    string Email,
    string Phone,
    bool RequiresApproval,
    string Message,
    ProfileChangeRequestDto? PendingRequest = null);

public enum ApprovalReviewOutcome
{
    Success,
    NotFound,
    Forbidden,
    InvalidState,
    EmailAlreadyInUse,
    ValidationError
}

public sealed record ApprovalReviewResult(
    ApprovalReviewOutcome Outcome,
    ProfileChangeRequestDto? Request = null,
    string? Error = null);

public sealed record ApprovalSummaryDto(
    int PendingCount,
    int ApprovedCount,
    int RejectedCount);

public interface IProfileChangeService
{
    Task<ProfileSubmitResult> SubmitAsync(
        Guid userId,
        SubmitProfileChangeCommand command,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProfileChangeRequestDto>> GetMyRequestsAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<MDMS.Application.Common.PagedResult<ProfileChangeRequestDto>> GetApprovalsAsync(
        ProfileChangeStatus? status,
        Guid? zoneId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default,
        bool historyOnly = false);

    Task<ApprovalSummaryDto> GetSummaryAsync(
        Guid? zoneId = null,
        CancellationToken cancellationToken = default);

    Task<ApprovalReviewResult> ApproveAsync(
        Guid requestId,
        string? note = null,
        CancellationToken cancellationToken = default);

    Task<ApprovalReviewResult> RejectAsync(
        Guid requestId,
        string reason,
        CancellationToken cancellationToken = default);
}
