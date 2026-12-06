using MDMS.Domain.Enums;

namespace MDMS.Application.Imports;

public sealed record CustomerImportRowInput(
    int RowNumber,
    string Name,
    string Email,
    string Phone,
    string? ZoneName);

public sealed record CustomerImportRowPreview(
    int RowNumber,
    string Name,
    string Email,
    string Phone,
    Guid? ResolvedZoneId,
    string? ResolvedZoneName,
    IReadOnlyList<string> Errors)
{
    public bool IsValid => Errors.Count == 0;
}

public sealed record CustomerImportPreviewDto(
    bool IsValid,
    string Policy,
    int TotalRows,
    int ValidCount,
    int ErrorCount,
    IReadOnlyList<string> FileErrors,
    IReadOnlyList<CustomerImportRowPreview> Rows);

public sealed record CustomerImportConfirmRequest(
    IReadOnlyList<CustomerImportRowInput> Rows);

public sealed record MeterImportRowInput(
    int RowNumber,
    string MeterNumber,
    string CustomerEmail,
    string? TariffCategory,
    string? Status,
    string? InitialReading,
    string? InstalledDate,
    string? ZoneName);

public sealed record MeterImportRowPreview(
    int RowNumber,
    string MeterNumber,
    string CustomerEmail,
    TariffCategory? TariffCategory,
    MeterStatus? Status,
    decimal? InitialReading,
    DateTimeOffset? InstalledDate,
    Guid? ResolvedOwnerId,
    Guid? ResolvedZoneId,
    string? ResolvedZoneName,
    IReadOnlyList<string> Errors)
{
    public bool IsValid => Errors.Count == 0;
}

public sealed record MeterImportPreviewDto(
    bool IsValid,
    string Policy,
    int TotalRows,
    int ValidCount,
    int ErrorCount,
    IReadOnlyList<string> FileErrors,
    IReadOnlyList<MeterImportRowPreview> Rows);

public sealed record MeterImportConfirmRequest(
    IReadOnlyList<MeterImportRowInput> Rows);

public sealed record CsvImportCommitResultDto(
    bool Succeeded,
    string Policy,
    int ImportedCount,
    IReadOnlyList<string> Errors);
