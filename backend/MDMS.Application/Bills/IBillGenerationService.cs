namespace MDMS.Application.Bills;

public interface IBillGenerationService
{
    Task<BillGenerationResult> GenerateAsync(
        DateOnly billingMonth,
        Guid? actorUserId = null,
        CancellationToken cancellationToken = default);
}

public sealed record BillGenerationResult(
    DateOnly BillingMonth,
    int GeneratedCount,
    int ExistingCount,
    IReadOnlyList<SkippedMeterDto> SkippedMeters,
    int EligibleCount = 0,
    DateTimeOffset? GeneratedAt = null);

public sealed record BillGenerationRunDto(
    Guid Id,
    DateOnly BillingMonth,
    int EligibleCount,
    int GeneratedCount,
    int ExistingCount,
    int SkippedCount,
    IReadOnlyList<SkippedMeterDto> SkippedMeters,
    Guid? TriggeredByUserId,
    string? TriggeredByName,
    DateTimeOffset GeneratedAt);

public sealed record SkippedMeterDto(Guid MeterId, string MeterNumber, string Reason);

public sealed record GenerateBillsRequest(DateOnly BillingMonth);
