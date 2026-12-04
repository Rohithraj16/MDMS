using MDMS.Application.Common;
using MDMS.Domain.Enums;

namespace MDMS.Application.Bills;

public interface IBillQueries
{
    Task<PagedResult<BillListItemDto>> GetPagedAsync(
        Guid customerId,
        PagedQuery query,
        BillStatus? status = null,
        CancellationToken cancellationToken = default);

    Task<BillDetailsDto?> GetByIdAsync(
        Guid id,
        Guid customerId,
        CancellationToken cancellationToken = default);

    Task<BillSummaryDto> GetSummaryAsync(Guid customerId, CancellationToken cancellationToken = default);
}
