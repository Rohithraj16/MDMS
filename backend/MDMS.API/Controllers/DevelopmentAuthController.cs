using MDMS.Application.Authentication;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MDMS.API.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/dev-auth")]
public sealed class DevelopmentAuthController(
    ApplicationDbContext dbContext,
    IJwtTokenService tokenService,
    IHostEnvironment hostEnvironment,
    IConfiguration configuration) : ControllerBase
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(15);

    [HttpPost("bootstrap")]
    [ProducesResponseType(typeof(DevelopmentBootstrapResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DevelopmentBootstrapResponse>> Bootstrap(
        [FromBody] DevelopmentBootstrapRequest request,
        CancellationToken cancellationToken)
    {
        if (!hostEnvironment.IsDevelopment() || !configuration.GetValue<bool>("SeedDevUsers"))
            return NotFound();

        var (email, role) = request.Role switch
        {
            "end-user" => ("end.user.one@mdms.example.test", Role.EndUser),
            "zone" => ("zone.admin.one@mdms.example.test", Role.ZoneAdmin),
            "enterprise" => ("enterprise.demo@mdms.example.test", Role.Enterprise),
            _ => ((string?)null, (Role?)null)
        };
        if (email is null || role is null)
            return BadRequest(CreateProblem(
                StatusCodes.Status400BadRequest,
                "Unsupported development role.",
                "role must be end-user, zone, or enterprise."));

        var user = await dbContext.DomainUsers.AsNoTracking()
            .SingleOrDefaultAsync(
                candidate => candidate.Email == email &&
                    candidate.Role == role.Value &&
                    candidate.IsActive,
                cancellationToken);
        if (user is null)
        {
            return NotFound(CreateProblem(
                StatusCodes.Status404NotFound,
                "Development account unavailable.",
                "The seeded account for this role is not available."));
        }

        var roleName = role.Value == Role.Enterprise ? "EnterpriseAdmin" : role.Value.ToString();
        var issuedToken = tokenService.CreateToken(user.Id, roleName, user.ZoneId, TokenLifetime);
        return Ok(new DevelopmentBootstrapResponse(issuedToken.Token, issuedToken.ExpiresAtUtc));
    }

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

public sealed record DevelopmentBootstrapRequest(string Role);

public sealed record DevelopmentBootstrapResponse(string AccessToken, DateTimeOffset ExpiresAt);
