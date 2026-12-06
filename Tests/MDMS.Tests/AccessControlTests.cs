using MDMS.API.Security;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Text.Json;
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
                new Claim("sub", userId.ToString()),
                new Claim("role", nameof(Role.ZoneAdmin)),
                new Claim("zone_id", zoneId.ToString())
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

    [Theory]
    [InlineData(StatusCodes.Status401Unauthorized, "Unauthorized")]
    [InlineData(StatusCodes.Status403Forbidden, "Forbidden")]
    public async Task JwtFailuresReturnProblemDetails(int statusCode, string title)
    {
        var context = new DefaultHttpContext();
        context.TraceIdentifier = "trace-test";
        context.Response.Body = new MemoryStream();

        await JwtProblemDetailsWriter.WriteAsync(context, statusCode, title, "Access denied.");

        Assert.Equal(statusCode, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal(statusCode, document.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(title, document.RootElement.GetProperty("title").GetString());
        Assert.Equal("trace-test", document.RootElement.GetProperty("traceId").GetString());
    }

    private sealed class TestController : ControllerBase
    {
    }
}
