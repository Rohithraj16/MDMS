using MDMS.Application.Common;
using MDMS.Domain.Enums;

namespace MDMS.Application.Meters;

public interface IMeterQueries
{
    Task<PagedResult<MeterListItemDto>> GetPagedAsync(PagedQuery query, Guid? zoneId = null, MeterStatus? status = null, CancellationToken cancellationToken = default);
    Task<MeterSummaryDto> GetSummaryAsync(Guid? zoneId = null, CancellationToken cancellationToken = default);
    Task<byte[]> ExportCsvAsync(PagedQuery query, Guid? zoneId = null, MeterStatus? status = null, CancellationToken cancellationToken = default);
    Task<MeterDetailsDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<PagedResult<MeterReadingDto>?> GetReadingsAsync(Guid meterId, DateOnly? from, DateOnly? to, string? range, int page, int pageSize, CancellationToken cancellationToken = default);
}

public interface IMeterService
{
    Task<MeterMutationResult> CreateAsync(CreateMeterRequest request, CancellationToken cancellationToken = default);
    Task<MeterMutationResult> UpdateAsync(Guid id, UpdateMeterRequest request, CancellationToken cancellationToken = default);
    Task<MeterMutationResult> UpdateStatusAsync(Guid id, MeterStatus status, CancellationToken cancellationToken = default);
}
