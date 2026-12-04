using MDMS.Domain.Enums;

namespace MDMS.Application.AuditLogs;

public sealed record AuditLogDto(
    Guid Id,
    DateTimeOffset Timestamp,
    string UserName,
    string Action,
    string Resource,
    AuditLogStatus Status);
