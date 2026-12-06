using MDMS.Domain.Enums;

namespace MDMS.Application.Zones;

public sealed record ZoneDto(
    Guid Id,
    string Name,
    string Location,
    string Pincode,
    string? Description,
    string AdminName,
    int TotalMeters,
    ZoneStatus Status,
    Guid? AdminUserId = null,
    double? Latitude = null,
    double? Longitude = null);

public sealed record ZoneSummaryDto(
    int TotalZones,
    int ActiveZones,
    int InactiveZones,
    int TotalMeters);

public sealed record CreateZoneRequest(
    string Name,
    string Location,
    string Pincode,
    string? Description,
    Guid AdminUserId,
    ZoneStatus Status = ZoneStatus.Active,
    double? Latitude = null,
    double? Longitude = null);

public sealed record UpdateZoneRequest(
    string Name,
    string Location,
    string Pincode,
    string? Description,
    Guid AdminUserId,
    ZoneStatus Status,
    double? Latitude = null,
    double? Longitude = null);

public sealed record UpdateZoneStatusRequest(ZoneStatus Status);

public enum ZoneMutationOutcome
{
    Success,
    NotFound,
    Forbidden,
    ValidationError,
    Conflict
}

public sealed record ZoneMutationResult(
    ZoneMutationOutcome Outcome,
    ZoneDto? Zone = null,
    string? ErrorMessage = null,
    IReadOnlyDictionary<string, string[]>? FieldErrors = null);
