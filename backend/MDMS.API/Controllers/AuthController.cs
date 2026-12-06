using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using MDMS.API.Security;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using DomainUser = MDMS.Domain.Entities.User;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    ApplicationDbContext dbContext,
    IJwtTokenService tokenService) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("login")]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AuthErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResponse>> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        var email = DomainUser.NormalizeEmail(request.Email);
        var user = await dbContext.DomainUsers
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Email == email, cancellationToken);

        if (user is null)
        {
            return Unauthorized(new AuthErrorResponse("AUTH_UNKNOWN_EMAIL", "No account exists for that email."));
        }

        if (!user.IsActive)
        {
            return Unauthorized(new AuthErrorResponse("AUTH_ACCOUNT_DEACTIVATED", "This account has been deactivated."));
        }

        if (!BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return Unauthorized(new AuthErrorResponse("AUTH_WRONG_PASSWORD", "The password is incorrect."));
        }

        var (token, expiresAt) = tokenService.CreateToken(user);
        return Ok(new LoginResponse(token, expiresAt, ToUserResponse(user)));
    }

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType(typeof(AuthUserResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AuthErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthUserResponse>> Me(CancellationToken cancellationToken)
    {
        var userIdValue = User.FindFirstValue("userId");
        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return Unauthorized(new AuthErrorResponse("AUTH_INVALID_TOKEN", "The access token is invalid."));
        }

        var user = await dbContext.DomainUsers
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (user is null)
        {
            return Unauthorized(new AuthErrorResponse("AUTH_USER_NOT_FOUND", "The account for this token no longer exists."));
        }

        if (!user.IsActive)
        {
            return Unauthorized(new AuthErrorResponse("AUTH_ACCOUNT_DEACTIVATED", "This account has been deactivated."));
        }

        return Ok(ToUserResponse(user));
    }

    private static AuthUserResponse ToUserResponse(DomainUser user) =>
        new(user.Id, user.Name, user.Email, user.Role.ToString(), user.ZoneId);
}

public sealed record LoginRequest(
    [param: Required, EmailAddress, MaxLength(320)] string Email,
    [param: Required] string Password);

public sealed record AuthUserResponse(Guid Id, string Name, string Email, string Role, Guid? ZoneId);

public sealed record LoginResponse(string Token, DateTimeOffset ExpiresAt, AuthUserResponse User);

public sealed record AuthErrorResponse(string ErrorCode, string Message);
