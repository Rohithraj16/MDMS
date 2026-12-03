using MDMS.Application.Common;

namespace MDMS.Application.Zones;

public interface IZoneQueryService
{
    Task<PagedResult<ZoneDto>> GetPagedAsync(PagedQuery query, CancellationToken cancellationToken = default);
    Task<ZoneDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
}
