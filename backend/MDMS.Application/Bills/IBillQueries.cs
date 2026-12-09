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

    Task<PagedResult<EnterpriseBillListItemDto>> GetAdminPagedAsync(
        PagedQuery query,
        Guid? zoneId = null,
        DateOnly? billingMonth = null,
        BillStatus? status = null,
        Guid? customerId = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new PagedResult<EnterpriseBillListItemDto>(Array.Empty<EnterpriseBillListItemDto>(), 0, query.Page, query.PageSize));

    Task<BillDetailsDto?> GetAccessibleByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<BillDetailsDto?>(null);

    Task<BillOverviewDto> GetOverviewAsync(
        Guid? zoneId = null,
        DateOnly? billingMonth = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new BillOverviewDto(0, 0, 0, 0, 0m, 0m, 0m, 0m, 0m));

    Task<IReadOnlyList<BillGenerationRunDto>> GetGenerationHistoryAsync(
        int count = 20,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<BillGenerationRunDto>>(Array.Empty<BillGenerationRunDto>());
}
