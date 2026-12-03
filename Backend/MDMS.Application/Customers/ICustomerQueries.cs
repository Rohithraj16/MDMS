using MDMS.Application.Common;
using MDMS.Domain.Enums;

namespace MDMS.Application.Customers;

public interface ICustomerQueries
{
    Task<PagedResult<CustomerListItemDto>> GetPagedAsync(
        PagedQuery query,
        Guid? zoneId = null,
        UserStatus? status = null,
        CancellationToken cancellationToken = default);

    Task<CustomerDetailsDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
}
