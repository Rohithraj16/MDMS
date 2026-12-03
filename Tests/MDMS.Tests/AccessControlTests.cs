using MDMS.API.Security;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using Xunit;

namespace MDMS.Tests;

public sealed class AccessControlTests
{
    [Fact]
    public void HttpCurrentUserReadsIdentityFromJwtClaims()
    {
        var userId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("userId", userId.ToString()),
                new Claim("role", nameof(Role.ZoneAdmin)),
                new Claim("zoneId", zoneId.ToString())
            ], "Bearer"))
        };
        var currentUser = new HttpCurrentUser(new HttpContextAccessor { HttpContext = context });

        Assert.Equal(userId, currentUser.UserId);
        Assert.Equal(Role.ZoneAdmin, currentUser.Role);
        Assert.Equal(zoneId, currentUser.ZoneId);
    }

    [Fact]
    public void ZoneWriteGuardReturnsForbiddenOnlyForZoneOutsideAdminScope()
    {
        var zoneId = Guid.NewGuid();
        var otherZoneId = Guid.NewGuid();
        var controller = new TestController();

        var forbidden = controller.ForbidIfOutsideCurrentZone(
            new TestCurrentUser(Role.ZoneAdmin, Guid.NewGuid(), zoneId),
            otherZoneId);
        var allowed = controller.ForbidIfOutsideCurrentZone(
            new TestCurrentUser(Role.ZoneAdmin, Guid.NewGuid(), zoneId),
            zoneId);
        var enterpriseAllowed = controller.ForbidIfOutsideCurrentZone(
            new TestCurrentUser(Role.Enterprise),
            otherZoneId);

        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<StatusCodeResult>(forbidden).StatusCode);
        Assert.Null(allowed);
        Assert.Null(enterpriseAllowed);
    }

    private sealed class TestController : ControllerBase
    {
    }
}
