using MDMS.Application.Common;
using MDMS.Domain.Enums;

namespace MDMS.Application.Users;

public interface IUserQueries
{
    Task<PagedResult<UserListItemDto>> GetPagedAsync(
        PagedQuery query,
        IReadOnlyCollection<Role>? roles = null,
        Guid? zoneId = null,
        UserStatus? status = null,
        CancellationToken cancellationToken = default);

    Task<UserStatusSummaryDto> GetStatusSummaryAsync(int year, CancellationToken cancellationToken = default);
}
