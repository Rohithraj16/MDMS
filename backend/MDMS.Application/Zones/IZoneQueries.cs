using MDMS.Application.Common;
using MDMS.Domain.Enums;

namespace MDMS.Application.Zones;

public interface IZoneQueries
{
    Task<PagedResult<ZoneDto>> GetPagedAsync(
        PagedQuery query,
        ZoneStatus? status = null,
        CancellationToken cancellationToken = default);

    Task<ZoneSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default);

    Task<ZoneDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
}

public interface IZoneService
{
    Task<ZoneMutationResult> CreateAsync(CreateZoneRequest request, CancellationToken cancellationToken = default);
    Task<ZoneMutationResult> UpdateAsync(Guid id, UpdateZoneRequest request, CancellationToken cancellationToken = default);
    Task<ZoneMutationResult> UpdateStatusAsync(Guid id, ZoneStatus status, CancellationToken cancellationToken = default);
}
