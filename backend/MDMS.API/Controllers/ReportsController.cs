using System.Globalization;
using MDMS.API.Security;
using MDMS.Application.Access;
using MDMS.Application.Common;
using MDMS.Application.Reports;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
[Route("api/reports")]
public sealed class ReportsController(
    IReportQueries reportQueries,
    ICurrentUserService currentUser,
    IResourceAccessService resourceAccessService,
    TimeProvider timeProvider) : ControllerBase
{
    [HttpGet("zone-comparison")]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
    [ProducesResponseType(typeof(IReadOnlyList<ZoneComparisonDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<ZoneComparisonDto>>> GetZoneComparison(
        [FromQuery] ZoneComparisonPeriod? period,
        CancellationToken cancellationToken)
    {
        if (!period.HasValue || !Enum.IsDefined(period.Value))
            return BadRequestProblem("period must be one of: Week, Month, Year.");

        return Ok(await reportQueries.GetZoneComparisonAsync(period.Value, cancellationToken));
    }

    [HttpGet("zone-trend")]
    [Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
    [ProducesResponseType(typeof(ZoneTrendDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ZoneTrendDto>> GetZoneTrend(
        [FromQuery] Guid? zoneId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] Guid? meterId,
        CancellationToken cancellationToken)
    {
        if (!zoneId.HasValue)
            return BadRequestProblem("zoneId is required.");
        if (!from.HasValue)
            return BadRequestProblem("from is required.");
        if (!to.HasValue)
            return BadRequestProblem("to is required.");
        if (from.Value > to.Value)
            return BadRequestProblem("from must be on or before to.");
        var access = await resourceAccessService.CheckZoneAsync(zoneId.Value, cancellationToken);
        if (access == ResourceAccessResult.Forbidden)
            return StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                StatusCodes.Status403Forbidden,
                "Forbidden",
                "You can only view reports for your zone."));
        if (access == ResourceAccessResult.NotFound)
            return NotFound(CreateProblem(
                StatusCodes.Status404NotFound,
                "Zone not found",
                $"No zone exists with id '{zoneId.Value}'."));

        var trend = await reportQueries.GetZoneTrendAsync(
            zoneId.Value,
            from.Value,
            to.Value,
            meterId,
            cancellationToken);
        return trend is null
            ? NotFound(CreateProblem(
                StatusCodes.Status404NotFound,
                "Report not found",
                "The requested zone or meter does not exist."))
            : Ok(trend);
    }

    [HttpGet("zone-consumption")]
    [Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
    [ProducesResponseType(typeof(ZoneConsumptionReportDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ZoneConsumptionReportDto>> GetZoneConsumption(
        [FromQuery] Guid? zoneId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] Guid? meterId,
        CancellationToken cancellationToken)
    {
        var effectiveZoneId = ResolveZoneId(zoneId, out var errorResult);
        if (errorResult is not null)
            return errorResult;

        var report = await reportQueries.GetZoneConsumptionReportAsync(
            effectiveZoneId!.Value, from, to, meterId, cancellationToken);
        return report is null
            ? NotFound(CreateProblem(StatusCodes.Status404NotFound, "Zone report not found", "The requested zone or meter was not found."))
            : Ok(report);
    }

    [HttpGet("zone-consumption/export")]
    [Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportZoneConsumptionCsv(
        [FromQuery] Guid? zoneId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] Guid? meterId,
        CancellationToken cancellationToken)
    {
        var effectiveZoneId = ResolveZoneId(zoneId, out var errorResult);
        if (errorResult is not null)
            return errorResult;

        var report = await reportQueries.GetZoneConsumptionReportAsync(
            effectiveZoneId!.Value, from, to, meterId, cancellationToken);
        if (report is null)
            return NotFound(CreateProblem(StatusCodes.Status404NotFound, "Zone report not found", "The requested zone or meter was not found."));

        var rows = new List<IReadOnlyList<string>>();
        foreach (var day in report.DailyUsage)
        {
            rows.Add(new[]
            {
                CsvFormatting.EscapeText("Daily"),
                CsvFormatting.EscapeText(day.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                CsvFormatting.EscapeText(report.ZoneName),
                CsvFormatting.FormatDecimal(day.ConsumptionKwh)
            });
        }

        foreach (var meter in report.MeterSummaries)
        {
            rows.Add(new[]
            {
                CsvFormatting.EscapeText("MeterSummary"),
                CsvFormatting.EscapeText(meter.MeterNumber),
                CsvFormatting.EscapeText(report.ZoneName),
                CsvFormatting.FormatDecimal(meter.TotalKwh)
            });
        }

        var bytes = CsvFormatting.BuildCsvBytes(["Section", "DateOrMeter", "Zone", "ConsumptionKwh"], rows);
        return File(bytes, "text/csv; charset=utf-8", $"zone-report-{report.ZoneName.ToLowerInvariant()}-{report.FromDate:yyyyMMdd}-{report.ToDate:yyyyMMdd}.csv");
    }

    [HttpGet("zone-consumption/export-pdf")]
    [Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportZoneConsumptionPdf(
        [FromQuery] Guid? zoneId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] Guid? meterId,
        CancellationToken cancellationToken)
    {
        var effectiveZoneId = ResolveZoneId(zoneId, out var errorResult);
        if (errorResult is not null)
            return errorResult;

        var report = await reportQueries.GetZoneConsumptionReportAsync(
            effectiveZoneId!.Value, from, to, meterId, cancellationToken);
        if (report is null)
            return NotFound(CreateProblem(StatusCodes.Status404NotFound, "Zone report not found", "The requested zone or meter was not found."));

        var doc = new SimplePdfDocument(
            "Zone Consumption Report",
            $"Zone: {report.ZoneName}",
            $"{report.FromDate:yyyy-MM-dd} to {report.ToDate:yyyy-MM-dd}",
            timeProvider.GetUtcNow());
        doc.AddKeyValue("Total Consumption (kWh)", report.TotalUsageKwh.ToString("0.###", CultureInfo.InvariantCulture));
        doc.AddKeyValue("Average Daily Usage (kWh)", report.AverageDailyUsageKwh.ToString("0.###", CultureInfo.InvariantCulture));
        doc.AddKeyValue("Meters Included", report.MeterCount.ToString(CultureInfo.InvariantCulture));

        doc.AddSectionHeading("Daily Consumption");
        doc.AddTable(
            ["Date", "Consumption (kWh)"],
            [180, 180],
            report.DailyUsage.Select(d => new[]
            {
                d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                d.ConsumptionKwh.ToString("0.###", CultureInfo.InvariantCulture)
            }));

        doc.AddSectionHeading("Meter Breakdown");
        doc.AddTable(
            ["Meter Number", "Total (kWh)", "Daily Avg (kWh)", "Peak Day (kWh)"],
            [150, 110, 120, 120],
            report.MeterSummaries.Select(m => new[]
            {
                m.MeterNumber,
                m.TotalKwh.ToString("0.###", CultureInfo.InvariantCulture),
                m.AverageDailyKwh.ToString("0.###", CultureInfo.InvariantCulture),
                m.PeakDailyKwh.ToString("0.###", CultureInfo.InvariantCulture)
            }));

        return File(doc.ToBytes(), "application/pdf", $"zone-report-{report.ZoneName.ToLowerInvariant()}-{report.FromDate:yyyyMMdd}-{report.ToDate:yyyyMMdd}.pdf");
    }

    [HttpGet("meter")]
    [Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
    [ProducesResponseType(typeof(MeterReportDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<MeterReportDto>> GetMeterReport(
        [FromQuery] Guid? meterId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        if (!meterId.HasValue)
            return BadRequest(CreateProblem(StatusCodes.Status400BadRequest, "Invalid query parameter", "meterId is required."));

        var report = await reportQueries.GetMeterReportAsync(meterId.Value, from, to, cancellationToken);
        return report is null
            ? NotFound(CreateProblem(StatusCodes.Status404NotFound, "Meter report not found", "No accessible meter exists for this report."))
            : Ok(report);
    }

    [HttpGet("meter/export")]
    [Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportMeterReportCsv(
        [FromQuery] Guid? meterId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        if (!meterId.HasValue)
            return BadRequest(CreateProblem(StatusCodes.Status400BadRequest, "Invalid query parameter", "meterId is required."));

        var report = await reportQueries.GetMeterReportAsync(meterId.Value, from, to, cancellationToken);
        if (report is null)
            return NotFound(CreateProblem(StatusCodes.Status404NotFound, "Meter report not found", "No accessible meter exists for this report."));

        var bytes = CsvFormatting.BuildCsvBytes(
            ["MeterNumber", "OwnerName", "ZoneName", "Date", "ConsumptionKwh"],
            report.DailyUsage.Select(d => new[]
            {
                CsvFormatting.EscapeText(report.MeterNumber),
                CsvFormatting.EscapeText(report.OwnerName),
                CsvFormatting.EscapeText(report.ZoneName),
                CsvFormatting.EscapeText(d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                CsvFormatting.FormatDecimal(d.ConsumptionKwh)
            }));
        return File(bytes, "text/csv; charset=utf-8", $"meter-report-{report.MeterNumber.ToLowerInvariant()}-{report.FromDate:yyyyMMdd}-{report.ToDate:yyyyMMdd}.csv");
    }

    [HttpGet("meter/export-pdf")]
    [Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportMeterReportPdf(
        [FromQuery] Guid? meterId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        if (!meterId.HasValue)
            return BadRequest(CreateProblem(StatusCodes.Status400BadRequest, "Invalid query parameter", "meterId is required."));

        var report = await reportQueries.GetMeterReportAsync(meterId.Value, from, to, cancellationToken);
        if (report is null)
            return NotFound(CreateProblem(StatusCodes.Status404NotFound, "Meter report not found", "No accessible meter exists for this report."));

        var doc = new SimplePdfDocument(
            "Meter Consumption Report",
            $"Meter: {report.MeterNumber} | Zone: {report.ZoneName} | Customer: {report.OwnerName}",
            $"{report.FromDate:yyyy-MM-dd} to {report.ToDate:yyyy-MM-dd}",
            timeProvider.GetUtcNow());
        doc.AddKeyValue("Status", report.Status.ToString());
        doc.AddKeyValue("Tariff Category", report.TariffCategory.ToString());
        doc.AddKeyValue("Latest Reading (kWh)", report.LatestReadingKwh.ToString("0.###", CultureInfo.InvariantCulture));
        doc.AddKeyValue("Total Consumption (kWh)", report.TotalConsumptionKwh.ToString("0.###", CultureInfo.InvariantCulture));
        doc.AddKeyValue("Average Daily (kWh)", report.AverageDailyKwh.ToString("0.###", CultureInfo.InvariantCulture));
        doc.AddKeyValue("Peak Daily (kWh)", report.PeakDailyKwh.ToString("0.###", CultureInfo.InvariantCulture));

        doc.AddSectionHeading("Daily Usage Breakdown");
        doc.AddTable(
            ["Date", "Consumption (kWh)"],
            [180, 180],
            report.DailyUsage.Select(d => new[]
            {
                d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                d.ConsumptionKwh.ToString("0.###", CultureInfo.InvariantCulture)
            }));

        return File(doc.ToBytes(), "application/pdf", $"meter-report-{report.MeterNumber.ToLowerInvariant()}-{report.FromDate:yyyyMMdd}-{report.ToDate:yyyyMMdd}.pdf");
    }

    [HttpGet("enterprise-comparison")]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
    [ProducesResponseType(typeof(EnterpriseComparisonReportDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<EnterpriseComparisonReportDto>> GetEnterpriseComparison(
        [FromQuery] string? period,
        CancellationToken cancellationToken)
    {
        if (!TryParsePeriod(period, out var parsedPeriod))
            return BadRequest(CreateProblem(StatusCodes.Status400BadRequest, "Invalid query parameter", "period must be week, month, or year."));

        return Ok(await reportQueries.GetEnterpriseComparisonReportAsync(parsedPeriod, cancellationToken));
    }

    [HttpGet("enterprise-comparison/export")]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportEnterpriseComparisonCsv(
        [FromQuery] string? period,
        CancellationToken cancellationToken)
    {
        if (!TryParsePeriod(period, out var parsedPeriod))
            return BadRequest(CreateProblem(StatusCodes.Status400BadRequest, "Invalid query parameter", "period must be week, month, or year."));

        var report = await reportQueries.GetEnterpriseComparisonReportAsync(parsedPeriod, cancellationToken);
        var bytes = CsvFormatting.BuildCsvBytes(
            ["ZoneName", "CurrentConsumptionKwh", "PreviousConsumptionKwh", "ChangePercent"],
            report.Zones.Select(z => new[]
            {
                CsvFormatting.EscapeText(z.ZoneName),
                CsvFormatting.FormatDecimal(z.CurrentConsumptionKwh),
                CsvFormatting.FormatDecimal(z.PreviousConsumptionKwh),
                z.ChangePercent.HasValue ? CsvFormatting.FormatDecimal(z.ChangePercent.Value) : string.Empty
            }));
        return File(bytes, "text/csv; charset=utf-8", $"enterprise-comparison-{report.Period.ToLowerInvariant()}-{report.ToDate:yyyyMMdd}.csv");
    }

    [HttpGet("enterprise-comparison/export-pdf")]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportEnterpriseComparisonPdf(
        [FromQuery] string? period,
        CancellationToken cancellationToken)
    {
        if (!TryParsePeriod(period, out var parsedPeriod))
            return BadRequest(CreateProblem(StatusCodes.Status400BadRequest, "Invalid query parameter", "period must be week, month, or year."));

        var report = await reportQueries.GetEnterpriseComparisonReportAsync(parsedPeriod, cancellationToken);
        var doc = new SimplePdfDocument(
            "Enterprise Zone Comparison Report",
            "Organization-wide zone consumption comparison",
            $"{report.Period} ({report.FromDate:yyyy-MM-dd} to {report.ToDate:yyyy-MM-dd})",
            timeProvider.GetUtcNow());
        doc.AddKeyValue("Total Consumption (kWh)", report.TotalConsumptionKwh.ToString("0.###", CultureInfo.InvariantCulture));
        doc.AddKeyValue("Previous Period (kWh)", report.PreviousTotalConsumptionKwh.ToString("0.###", CultureInfo.InvariantCulture));
        doc.AddKeyValue("Average Per Zone (kWh)", report.AverageZoneConsumptionKwh.ToString("0.###", CultureInfo.InvariantCulture));
        doc.AddKeyValue("Highest Zone", report.HighestZoneName ?? "None");

        doc.AddSectionHeading("Zone Breakdown");
        doc.AddTable(
            ["Zone", "Current (kWh)", "Previous (kWh)", "Change (%)"],
            [170, 120, 120, 90],
            report.Zones.Select(z => new[]
            {
                z.ZoneName,
                z.CurrentConsumptionKwh.ToString("0.###", CultureInfo.InvariantCulture),
                z.PreviousConsumptionKwh.ToString("0.###", CultureInfo.InvariantCulture),
                z.ChangePercent.HasValue ? z.ChangePercent.Value.ToString("0.##", CultureInfo.InvariantCulture) + "%" : "N/A"
            }));

        return File(doc.ToBytes(), "application/pdf", $"enterprise-comparison-{report.Period.ToLowerInvariant()}-{report.ToDate:yyyyMMdd}.pdf");
    }

    private Guid? ResolveZoneId(Guid? requestedZoneId, out ActionResult? errorResult)
    {
        if (currentUser.Role == Role.ZoneAdmin)
        {
            if (!currentUser.ZoneId.HasValue)
            {
                errorResult = StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                    StatusCodes.Status403Forbidden, "Forbidden", "No zone is assigned to this administrator."));
                return null;
            }

            if (requestedZoneId.HasValue && requestedZoneId.Value != currentUser.ZoneId.Value)
            {
                errorResult = StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                    StatusCodes.Status403Forbidden, "Forbidden", "You can only access reports for your assigned zone."));
                return null;
            }

            errorResult = null;
            return currentUser.ZoneId.Value;
        }

        if (!requestedZoneId.HasValue)
        {
            errorResult = BadRequest(CreateProblem(StatusCodes.Status400BadRequest, "Invalid query parameter", "zoneId is required."));
            return null;
        }

        errorResult = null;
        return requestedZoneId.Value;
    }

    private static bool TryParsePeriod(string? period, out ZoneComparisonPeriod parsed)
    {
        var normalized = string.IsNullOrWhiteSpace(period) ? "month" : period.Trim().ToLowerInvariant();
        switch (normalized)
        {
            case "week":
                parsed = ZoneComparisonPeriod.Week;
                return true;
            case "month":
                parsed = ZoneComparisonPeriod.Month;
                return true;
            case "year":
                parsed = ZoneComparisonPeriod.Year;
                return true;
            default:
                parsed = default;
                return false;
        }
    }

    private BadRequestObjectResult BadRequestProblem(string detail) =>
        BadRequest(CreateProblem(
            StatusCodes.Status400BadRequest,
            "Invalid query parameter",
            detail));

    private ProblemDetails CreateProblem(int status, string title, string detail)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = HttpContext.Request.Path
        };
        problem.Extensions["traceId"] = HttpContext.TraceIdentifier;
        return problem;
    }
}
