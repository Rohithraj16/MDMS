using MDMS.API.Controllers;
using MDMS.Application.Access;
using MDMS.Application.Dashboards;
using MDMS.Application.Reports;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace MDMS.Tests;

public sealed class DashboardControllerTests
{
    [Fact]
    public async Task GetEnterprise_ReturnsDashboardFromQueries()
    {
        var expected = new EnterpriseDashboardDto(
            2,
            10,
            1,
            [new ZoneConsumptionDto(Guid.NewGuid(), "North", 125m)],
            [new CriticalAlertDto(
                Guid.NewGuid(),
                DateTimeOffset.UtcNow,
                AlertSeverity.Critical,
                AlertStatus.Open,
                "North",
                "MTR-1")]);
        var controller = new DashboardController(
            new StubDashboardQueries(expected),
            new TestCurrentUser(Role.Enterprise),
            new TestResourceAccessService())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };

        var result = await controller.GetEnterprise(null, CancellationToken.None);

        Assert.Same(expected, Assert.IsType<OkObjectResult>(result.Result).Value);
    }

    private sealed class StubDashboardQueries(EnterpriseDashboardDto enterprise) : IDashboardQueries
    {
        public Task<EnterpriseDashboardDto> GetEnterpriseAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(enterprise);

        public Task<EnterpriseDashboardDto> GetEnterpriseAsync(
            ConsumptionRange range,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(enterprise);

        public Task<IReadOnlyList<EnterpriseMapZoneDto>> GetEnterpriseMapAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<EnterpriseMapZoneDto>>([]);

        public Task<DateOnly?> GetZoneDataThroughAsync(
            Guid zoneId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<DateOnly?>(null);

        public Task<EndUserDashboardDto?> GetEndUserAsync(
            Guid userId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<EndUserDashboardDto?>(null);

        public Task<ZoneDashboardDto?> GetZoneAsync(
            Guid zoneId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<ZoneDashboardDto?>(null);

        public Task<IReadOnlyList<ConsumptionPointDto>?> GetConsumptionAsync(
            ConsumptionScope scope,
            Guid? id,
            ConsumptionRange range,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ConsumptionPointDto>?>([]);
    }
}
