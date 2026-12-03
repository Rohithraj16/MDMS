using MDMS.Domain.Enums;

namespace MDMS.Application.Meters;

public sealed record MeterListItemDto(Guid Id, string MeterNumber, string OwnerName, Guid ZoneId, string ZoneName, MeterStatus Status, decimal LastReading, DateTimeOffset? LastReadingAt);
public sealed record MeterDetailsDto(Guid Id, string MeterNumber, string OwnerName, Guid ZoneId, string ZoneName, MeterStatus Status, decimal LastReading, DateTimeOffset? LastReadingAt, string? Address, DateTimeOffset InstalledDate, TariffCategory TariffCategory);
public sealed record MeterReadingDto(DateTimeOffset Timestamp, decimal Value, decimal? Difference, string? Notes);
