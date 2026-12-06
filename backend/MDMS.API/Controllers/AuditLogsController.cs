using System.Globalization;
using MDMS.API.Security;
using MDMS.Application.AuditLogs;
using MDMS.Application.Common;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
[Route("api/audit-logs")]
public sealed class AuditLogsController(
    IAuditLogQueries auditLogQueries,
    TimeProvider timeProvider) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<AuditLogDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<AuditLogDto>>> GetPaged(
        [FromQuery] PagedQuery query,
        [FromQuery] Guid? userId,
        [FromQuery] AuditLogStatus? status,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        return Ok(await auditLogQueries.GetPagedAsync(
            query, userId, status, from, to, cancellationToken));
    }

    [HttpGet("export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ExportCsv(
        [FromQuery] PagedQuery query,
        [FromQuery] Guid? userId,
        [FromQuery] AuditLogStatus? status,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        var bytes = await auditLogQueries.ExportCsvAsync(
            query, userId, status, from, to, cancellationToken);
        return File(bytes, "text/csv; charset=utf-8", $"audit-logs-{DateTime.UtcNow:yyyyMMdd-HHmmss}.csv");
    }

    [HttpGet("export-pdf")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ExportPdf(
        [FromQuery] PagedQuery query,
        [FromQuery] Guid? userId,
        [FromQuery] AuditLogStatus? status,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        var rows = await auditLogQueries.GetFilteredAsync(
            query, userId, status, from, to, 1000, cancellationToken);
        var periodLabel = from.HasValue || to.HasValue
            ? $"{(from.HasValue ? from.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "Beginning")} to {(to.HasValue ? to.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "Present")}"
            : "All recorded activity";

        var doc = new SimplePdfDocument(
            "Audit Log Export",
            $"Status: {(status?.ToString() ?? "All")} | Search: {(string.IsNullOrWhiteSpace(query.Search) ? "None" : query.Search.Trim())}",
            periodLabel,
            timeProvider.GetUtcNow());
        doc.AddKeyValue("Records Exported", rows.Count.ToString(CultureInfo.InvariantCulture));
        doc.AddSectionHeading("Audit Trail");
        doc.AddTable(
            ["Timestamp (UTC)", "User", "Action", "Resource", "Status"],
            [115, 110, 80, 145, 60],
            rows.Select(row => new[]
            {
                row.Timestamp.ToUniversalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                row.UserName,
                row.Action,
                row.Resource,
                row.Status.ToString()
            }));

        return File(doc.ToBytes(), "application/pdf", $"audit-logs-{DateTime.UtcNow:yyyyMMdd-HHmmss}.pdf");
    }
}
