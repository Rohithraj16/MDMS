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
    ZoneStatus Status);
