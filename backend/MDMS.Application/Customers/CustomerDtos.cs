using MDMS.Application.Meters;
using MDMS.Domain.Enums;

namespace MDMS.Application.Customers;

public sealed record CustomerListItemDto(
    Guid Id,
    string Name,
    string Email,
    string Phone,
    Guid? ZoneId,
    string? ZoneName,
    int MeterCount,
    UserStatus Status,
    bool InvitePending = false);

public sealed record CustomerDetailsDto(
    Guid Id,
    string Name,
    string Email,
    string Phone,
    Guid? ZoneId,
    string? ZoneName,
    int MeterCount,
    UserStatus Status,
    IReadOnlyList<MeterListItemDto> Meters,
    bool InvitePending = false);
