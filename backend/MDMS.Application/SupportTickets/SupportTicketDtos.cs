using MDMS.Application.Common;
using MDMS.Domain.Enums;

namespace MDMS.Application.SupportTickets;

public sealed record SupportTicketDto(
    Guid Id,
    string TicketNumber,
    Guid UserId,
    string UserName,
    string UserEmail,
    Guid? ZoneId,
    string? ZoneName,
    Guid? BillId,
    DateOnly? BillMonth,
    Guid? PaymentId,
    string? PaymentTransactionId,
    SupportTicketCategory Category,
    string Subject,
    string Description,
    SupportTicketStatus Status,
    string? ResolutionNote,
    Guid? AssignedToUserId,
    string? AssignedToName,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ResolvedAt);

public sealed record SupportTicketHistoryItemDto(
    Guid Id,
    string Action,
    string Details,
    string ActorName,
    DateTimeOffset Timestamp);

public sealed record SupportTicketDetailsDto(
    SupportTicketDto Ticket,
    IReadOnlyList<SupportTicketHistoryItemDto> History);

public sealed record SupportTicketSummaryDto(
    int OpenCount,
    int InProgressCount,
    int ResolvedCount,
    int ClosedCount);

public sealed record CreateSupportTicketCommand(
    SupportTicketCategory Category,
    string Subject,
    string Description,
    Guid? BillId = null,
    Guid? PaymentId = null);

public sealed record UpdateSupportTicketStatusCommand(
    SupportTicketStatus Status,
    string? ResolutionNote = null,
    Guid? AssignedToUserId = null);

public enum SupportTicketOperationOutcome
{
    Success,
    NotFound,
    Forbidden,
    ValidationError,
    InvalidState
}

public sealed record SupportTicketOperationResult<T>(
    SupportTicketOperationOutcome Outcome,
    T? Value = default,
    string? Error = null,
    IReadOnlyDictionary<string, string[]>? FieldErrors = null);

public interface ISupportTicketService
{
    Task<SupportTicketOperationResult<SupportTicketDetailsDto>> CreateAsync(
        CreateSupportTicketCommand command,
        CancellationToken cancellationToken = default);

    Task<PagedResult<SupportTicketDto>> GetPagedAsync(
        PagedQuery query,
        SupportTicketStatus? status = null,
        SupportTicketCategory? category = null,
        Guid? zoneId = null,
        CancellationToken cancellationToken = default);

    Task<SupportTicketSummaryDto> GetSummaryAsync(
        Guid? zoneId = null,
        CancellationToken cancellationToken = default);

    Task<SupportTicketOperationResult<SupportTicketDetailsDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<SupportTicketOperationResult<SupportTicketDetailsDto>> AddFollowUpAsync(
        Guid id,
        string note,
        CancellationToken cancellationToken = default);

    Task<SupportTicketOperationResult<SupportTicketDetailsDto>> UpdateStatusAsync(
        Guid id,
        UpdateSupportTicketStatusCommand command,
        CancellationToken cancellationToken = default);
}
