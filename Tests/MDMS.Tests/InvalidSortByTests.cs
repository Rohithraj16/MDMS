using MDMS.API.Controllers;
using MDMS.API.Middleware;
using MDMS.Application.Common;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Repositories;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MDMS.Tests;

public sealed class InvalidSortByTests
{
    [Fact]
    public async Task GetPaged_InvalidSortBy_ReturnsBadRequest()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var dbContext = new ApplicationDbContext(options);
        var queries = new MeterQueries(dbContext, new TestCurrentUser(Role.Enterprise));
        var controller = new MetersController(queries, null!, null!, new TestResourceAccessService());
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/api/meters";
        httpContext.Response.Body = new MemoryStream();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

        var middleware = new ExceptionHandlingMiddleware(
            async _ =>
            {
                await controller.GetPaged(
                    new PagedQuery { SortBy = "unsupported" },
                    null,
                    null,
                    CancellationToken.None);
            },
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(httpContext);

        Assert.Equal(StatusCodes.Status400BadRequest, httpContext.Response.StatusCode);
        Assert.Equal("application/problem+json", httpContext.Response.ContentType);
    }
}
