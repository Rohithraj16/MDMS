using MDMS.API.Controllers;
using MDMS.Application.Access;
using MDMS.Application.Reports;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace MDMS.Tests;

public sealed class ReportsControllerTests
{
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
        var controller = CreateController(queries, new TestCurrentUser(Role.ZoneAdmin, zoneId: zoneId));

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
            new TestCurrentUser(Role.ZoneAdmin, zoneId: Guid.NewGuid()));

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
        var controller = CreateController(
            queries,
            new TestCurrentUser(Role.ZoneAdmin, zoneId: Guid.NewGuid()));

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
        ICurrentUser currentUser)
    {
        var controller = new ReportsController(queries, currentUser)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
        return controller;
    }

    private sealed class StubReportQueries(ZoneTrendDto? trend) : IReportQueries
    {
        public Guid? ZoneId { get; private set; }
        public DateOnly? From { get; private set; }
        public DateOnly? To { get; private set; }
        public int CallCount { get; private set; }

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
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ZoneComparisonDto>>([]);
    }
}
