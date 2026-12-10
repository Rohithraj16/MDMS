using MDMS.Domain.Enums;

namespace MDMS.Application.Meters;

public sealed record MeterListItemDto(Guid Id, string MeterNumber, string OwnerName, Guid ZoneId, string ZoneName, MeterStatus Status, decimal LastReading, DateTimeOffset? LastReadingAt, string? DeactivatedReason = null, DateTimeOffset? DeactivatedAt = null);
public sealed record MeterDetailsDto(Guid Id, string MeterNumber, string OwnerName, Guid ZoneId, string ZoneName, MeterStatus Status, decimal LastReading, DateTimeOffset? LastReadingAt, string? Address, DateTimeOffset InstalledDate, TariffCategory TariffCategory, Guid? OwnerUserId = null, string? DeactivatedReason = null, DateTimeOffset? DeactivatedAt = null);
public sealed record MeterStatusHistoryItemDto(Guid Id, string Action, string Details, string ActorName, DateTimeOffset Timestamp);
public sealed record MeterReadingDto(DateTimeOffset Timestamp, decimal Value, decimal? Difference, string? Notes);
public sealed record MeterConsumptionPointDto(DateTimeOffset BucketStartUtc, decimal ConsumptionKwh);

public sealed record MeterSummaryDto(
    int Total,
    int Active,
    int Inactive,
    int Faulty,
    int Retired);

public sealed record CreateMeterRequest(
    string MeterNumber,
    Guid CustomerId,
    Guid? ZoneId = null,
    TariffCategory? TariffCategory = null,
    MeterStatus? Status = null,
    decimal? LastReading = null);

public sealed record UpdateMeterRequest(
    string MeterNumber,
    Guid CustomerId,
    Guid ZoneId,
    TariffCategory TariffCategory,
    MeterStatus Status);

public sealed record UpdateMeterStatusRequest(MeterStatus Status, string? Reason = null);

public enum MeterMutationOutcome
{
    Success,
    NotFound,
    Forbidden,
    ValidationError,
    Conflict
}

public sealed record MeterMutationResult(
    MeterMutationOutcome Outcome,
    MeterDetailsDto? Meter = null,
    string? ErrorMessage = null,
    IReadOnlyDictionary<string, string[]>? FieldErrors = null);
