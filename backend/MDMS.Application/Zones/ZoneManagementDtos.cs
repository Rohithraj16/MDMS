using MDMS.Domain.Enums;

namespace MDMS.Application.Zones;

public sealed record ZoneAdminAssignment(
    string FullName,
    string Email,
    string? PhoneNumber,
    string? Password = null);

public sealed record CreateZoneCommand(
    string Name,
    string Location,
    string Pincode,
    decimal Latitude,
    decimal Longitude,
    string? Description,
    ZoneAdminAssignment? Admin);

public sealed record UpdateZoneCommand(
    Guid Id,
    string Name,
    string Location,
    string Pincode,
    decimal Latitude,
    decimal Longitude,
    string? Description,
    uint Version);

public sealed record ChangeZoneStatusCommand(
    Guid Id,
    ZoneStatus Status,
    uint Version,
    bool ConfirmDeactivation,
    int? ExpectedAffectedMeters);

public sealed record AssignZoneAdminCommand(
    Guid ZoneId,
    uint Version,
    Guid? ExistingAdminUserId = null,
    ZoneAdminAssignment? NewAdmin = null);

public sealed record ZoneStatusChangeDto(
    ZoneDto Zone,
    int AffectedMeters,
    bool ConfirmationRequired,
    bool Changed);

public enum ZoneManagementOutcome
{
    Success,
    NotFound,
    Conflict,
    ConfirmationRequired,
    InvalidAdmin,
    Failed
}

public sealed record ZoneManagementResult<T>(
    ZoneManagementOutcome Outcome,
    T? Value = default,
    IReadOnlyList<string>? Errors = null);
