using MDMS.Application.Access;
using MDMS.Application.Dashboards;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Roles = "EndUser,Enterprise")]
[Route("api/dashboard")]
public sealed class DashboardController(
    IDashboardQueries dashboardQueries,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("end-user")]
    [ProducesResponseType(typeof(EndUserDashboardDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EndUserDashboardDto>> GetEndUser(
        [FromQuery] Guid? userId,
        [FromQuery] string? range,
        CancellationToken cancellationToken)
    {
        if (!userId.HasValue)
            return BadRequestProblem("userId is required.");
        if (currentUser.Role == Role.EndUser && currentUser.UserId != userId.Value)
            return StatusCode(
                StatusCodes.Status403Forbidden,
                CreateProblem(StatusCodes.Status403Forbidden, "Forbidden", "You can only view your own dashboard."));

        var parsedRange = DashboardRange.Week;
        if (!string.IsNullOrWhiteSpace(range) &&
            (!Enum.TryParse(range, true, out parsedRange) || !Enum.IsDefined(parsedRange)))
        {
            return BadRequestProblem("range must be one of: day, week, month, year.");
        }

        var dashboard = await dashboardQueries.GetEndUserAsync(userId.Value, parsedRange, cancellationToken);
        return dashboard is null
            ? NotFound(CreateProblem(
                StatusCodes.Status404NotFound,
                "Customer not found",
                $"No end user exists with id '{userId.Value}'."))
            : Ok(dashboard);
    }

    private BadRequestObjectResult BadRequestProblem(string detail) =>
        BadRequest(CreateProblem(StatusCodes.Status400BadRequest, "Invalid query parameter", detail));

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
