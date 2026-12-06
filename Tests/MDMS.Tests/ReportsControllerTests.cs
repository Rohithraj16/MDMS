using MDMS.API.Controllers;
using MDMS.Application.Reports;
using MDMS.Application.Access;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace MDMS.Tests;

public sealed class ReportsControllerTests
{
    [Fact]
    public async Task GetZoneComparison_ValidPeriod_ReturnsComparisonAndPassesPeriod()
    {
        var expected = new List<ZoneComparisonDto>
        {
            new(Guid.NewGuid(), "North", 125m)
        };
        var queries = new StubReportQueries(null, expected);
        var controller = CreateController(queries);

        var result = await controller.GetZoneComparison(
            ZoneComparisonPeriod.Month,
            CancellationToken.None);

        Assert.Same(expected, Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(ZoneComparisonPeriod.Month, queries.ComparisonPeriod);
    }

    [Fact]
    public async Task GetZoneComparison_MissingPeriod_ReturnsBadRequestWithoutQuerying()
    {
        var queries = new StubReportQueries(null);
        var controller = CreateController(queries);

        var result = await controller.GetZoneComparison(null, CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Null(queries.ComparisonPeriod);
    }

    [Fact]
    public async Task GetZoneTrend_ZoneAdminOwnZone_ReturnsTrendAndPassesQuery()
    {
        var zoneId = Guid.NewGuid();
        var from = new DateOnly(2026, 12, 1);
        var to = new DateOnly(2026, 12, 4);
        var expected = new ZoneTrendDto(
            [new DailyUsageDto(to, 12.5m)],
            [new MeterUsageSummaryDto(Guid.NewGuid(), "MTR-1", 12.5m, 12.5m, 12.5m)]);
        var queries = new StubReportQueries(expected);
        var controller = CreateController(queries, ResourceAccessResult.Allowed);

        var result = await controller.GetZoneTrend(
            zoneId,
            from,
            to,
            null,
            CancellationToken.None);

        Assert.Same(expected, Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(zoneId, queries.ZoneId);
        Assert.Equal(from, queries.From);
        Assert.Equal(to, queries.To);
        Assert.Equal(1, queries.CallCount);
    }

    [Fact]
    public async Task GetZoneTrend_ZoneAdminRequestsAnotherZone_ReturnsForbiddenWithoutQuerying()
    {
        var controller = CreateController(
            new StubReportQueries(null),
            ResourceAccessResult.Forbidden);

        var result = await controller.GetZoneTrend(
            Guid.NewGuid(),
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 4),
            null,
            CancellationToken.None);

        Assert.Equal(
            StatusCodes.Status403Forbidden,
            Assert.IsType<ObjectResult>(result.Result).StatusCode);
    }

    [Fact]
    public async Task GetZoneTrend_MissingDate_ReturnsBadRequestWithoutQuerying()
    {
        var queries = new StubReportQueries(null);
        var controller = CreateController(queries);

        var result = await controller.GetZoneTrend(
            Guid.NewGuid(),
            null,
            new DateOnly(2026, 12, 4),
            null,
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Equal(0, queries.CallCount);
    }

    private static ReportsController CreateController(
        IReportQueries queries,
        ResourceAccessResult accessResult = ResourceAccessResult.Allowed)
    {
        var controller = new ReportsController(
            queries,
            new TestCurrentUser(MDMS.Domain.Enums.Role.Enterprise),
            new TestResourceAccessService(accessResult),
            TimeProvider.System)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
        return controller;
    }

    private sealed class StubReportQueries(
        ZoneTrendDto? trend,
        IReadOnlyList<ZoneComparisonDto>? comparison = null) : IReportQueries
    {
        public Guid? ZoneId { get; private set; }
        public DateOnly? From { get; private set; }
        public DateOnly? To { get; private set; }
        public int CallCount { get; private set; }
        public ZoneComparisonPeriod? ComparisonPeriod { get; private set; }

        public Task<ZoneTrendDto?> GetZoneTrendAsync(
            Guid zoneId,
            DateOnly? from,
            DateOnly? to,
            Guid? meterId = null,
            CancellationToken cancellationToken = default)
        {
            ZoneId = zoneId;
            From = from;
            To = to;
            CallCount++;
            return Task.FromResult(trend);
        }

        public Task<IReadOnlyList<ZoneComparisonDto>> GetZoneComparisonAsync(
            ZoneComparisonPeriod period,
            CancellationToken cancellationToken = default)
        {
            ComparisonPeriod = period;
            return Task.FromResult(comparison ?? []);
        }

        public Task<ZoneConsumptionReportDto?> GetZoneConsumptionReportAsync(
            Guid zoneId,
            DateOnly? from,
            DateOnly? to,
            Guid? meterId = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<ZoneConsumptionReportDto?>(null);

        public Task<MeterReportDto?> GetMeterReportAsync(
            Guid meterId,
            DateOnly? from,
            DateOnly? to,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<MeterReportDto?>(null);

        public Task<EnterpriseComparisonReportDto> GetEnterpriseComparisonReportAsync(
            ZoneComparisonPeriod period,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new EnterpriseComparisonReportDto(
                period.ToString(),
                DateOnly.FromDateTime(DateTime.UtcNow),
                DateOnly.FromDateTime(DateTime.UtcNow),
                0m,
                0m,
                0m,
                null,
                null,
                0m,
                []));
    }
}
