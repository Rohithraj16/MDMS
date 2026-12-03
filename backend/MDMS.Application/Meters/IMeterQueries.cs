using MDMS.Application.Common;
using MDMS.Domain.Enums;

namespace MDMS.Application.Meters;

public interface IMeterQueries
{
    Task<PagedResult<MeterListItemDto>> GetPagedAsync(PagedQuery query, Guid? zoneId = null, MeterStatus? status = null, CancellationToken cancellationToken = default);
    Task<MeterDetailsDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<PagedResult<MeterReadingDto>?> GetReadingsAsync(Guid meterId, DateOnly? from, DateOnly? to, string? range, int page, int pageSize, CancellationToken cancellationToken = default);
}
