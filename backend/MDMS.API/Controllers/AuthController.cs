using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using MDMS.API.Security;
using MDMS.Application.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
[Route("api/auth")]
public sealed class AuthController(IAuthService authService) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("login")]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<LoginResponse>> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authService.LoginAsync(
            request.Email,
            request.Password,
            cancellationToken);

        if (result.Code == LoginResultCode.Success && result.Response is not null)
        {
            return Ok(result.Response);
        }

        return result.Code switch
        {
            LoginResultCode.InvalidCredentials => Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Invalid email or password",
                detail: "Invalid email or password"),
            LoginResultCode.AccountDeactivated => Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Account deactivated",
                detail: "This account has been deactivated."),
            LoginResultCode.AccountNotConfigured => Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Account not configured",
                detail: "This account is not configured for access."),
            _ => throw new InvalidOperationException("The authentication service returned an invalid result.")
        };
    }

    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var userId))
            return Unauthorized();
        await authService.LogLogoutAsync(userId, cancellationToken);
        return NoContent();
    }

    [Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
    [HttpGet("me")]
    [ProducesResponseType(typeof(AuthUserResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthUserResponse>> Me(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var userId))
        {
            return Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Invalid access token",
                detail: "The access token is invalid.");
        }

        var user = await authService.GetCurrentUserAsync(userId, cancellationToken);
        if (user is null)
        {
            return Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Account unavailable",
                detail: "The account for this token is not available.");
        }

        return Ok(new AuthUserResponse(user.Id, user.Name, user.Email, user.Role, user.ZoneId));
    }
}

public sealed record LoginRequest(
    [param: Required, EmailAddress, MaxLength(320)] string Email,
    [param: Required] string Password);

public sealed record AuthUserResponse(Guid Id, string Name, string Email, string Role, Guid? ZoneId);

public sealed record AuthErrorResponse(string ErrorCode, string Message);
