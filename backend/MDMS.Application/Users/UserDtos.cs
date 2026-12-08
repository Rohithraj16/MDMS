using MDMS.Domain.Enums;

namespace MDMS.Application.Users;

public sealed record UserListItemDto(
    Guid Id,
    string Name,
    string Email,
    Role Role,
    string? ZoneName,
    UserStatus Status,
    bool InvitePending = false);

public sealed record UserStatusSummaryDto(int Year, int Active, int Deactivated);
