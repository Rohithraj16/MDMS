using MDMS.Domain.Enums;

namespace MDMS.Application.Zones;

public sealed record ZoneDto(
    Guid Id,
    string Name,
    string Location,
    string Pincode,
    decimal? Latitude,
    decimal? Longitude,
    string? Description,
    string? AdminName,
    int TotalMeters,
    ZoneStatus Status,
    uint Version);
