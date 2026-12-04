using MDMS.Application.Common;
using MDMS.Domain.Enums;

namespace MDMS.Application.AuditLogs;

public interface IAuditLogQueries
{
    Task<PagedResult<AuditLogDto>> GetPagedAsync(
        PagedQuery query,
        Guid? userId = null,
        AuditLogStatus? status = null,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default);
}
