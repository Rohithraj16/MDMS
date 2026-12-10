using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using MDMS.API.Middleware;
using MDMS.API.Security;
using MDMS.Application.Authentication;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
[Route("api/auth")]
public sealed class AuthController(IAuthService authService) : ControllerBase
{
    private const string InvalidCredentialsMessage = "Invalid email, password or role";

    [AllowAnonymous]
    [HttpGet("csrf")]
    [ProducesResponseType(typeof(CsrfTokenResponse), StatusCodes.Status200OK)]
    public ActionResult<CsrfTokenResponse> GetCsrfToken(
        [FromServices] IAntiforgery antiforgery,
        [FromServices] IHostEnvironment hostEnvironment)
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        if (tokens.RequestToken is not null)
        {
            Response.Cookies.Append(
                AuthCookieNames.CsrfCookie,
                tokens.RequestToken,
                BuildCookieOptions(httpOnly: false, hostEnvironment, expires: null));
        }

        return Ok(new CsrfTokenResponse(tokens.RequestToken ?? string.Empty));
    }

    [AllowAnonymous]
    [EnableRateLimiting("AuthLogin")]
    [HttpPost("login")]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<LoginResponse>> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authService.LoginAsync(
            request.Email,
            request.Password,
            request.Role,
            request.RememberMe,
            cancellationToken);

        if (result.Code == LoginResultCode.Success && result.Response is not null)
        {
            SetSessionCookies(result.Response, request.RememberMe);
            return Ok(result.Response);
        }

        return result.Code switch
        {
            LoginResultCode.InvalidCredentials => Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: InvalidCredentialsMessage,
                detail: InvalidCredentialsMessage),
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

    [AllowAnonymous]
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        ClearSessionCookie();

        if (Guid.TryParse(User?.FindFirstValue("sub"), out var userId))
        {
            await authService.LogLogoutAsync(userId, cancellationToken);
        }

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

    private void SetSessionCookies(LoginResponse response, bool rememberMe)
    {
        var httpContext = HttpContext;
        var services = httpContext?.RequestServices;
        if (httpContext is null || services is null || Response is null)
            return;

        var hostEnvironment = services.GetService<IHostEnvironment>();
        Response.Cookies.Append(
            AuthCookieNames.SessionCookie,
            response.Token,
            BuildCookieOptions(
                httpOnly: true,
                hostEnvironment,
                expires: rememberMe ? response.ExpiresAtUtc : null));

        // Clear any prior anonymous/previous-user CSRF cookies so the client fetches
        // a fresh token bound to the newly authenticated session from GET /api/auth/csrf.
        ClearCsrfCookies(hostEnvironment);
    }

    private void ClearSessionCookie()
    {
        if (HttpContext?.RequestServices is null || Response is null)
            return;

        var hostEnvironment = HttpContext.RequestServices.GetService<IHostEnvironment>();
        Response.Cookies.Delete(
            AuthCookieNames.SessionCookie,
            BuildCookieOptions(httpOnly: true, hostEnvironment, expires: null));
        ClearCsrfCookies(hostEnvironment);
    }

    private void ClearCsrfCookies(IHostEnvironment? hostEnvironment)
    {
        Response.Cookies.Delete(
            AuthCookieNames.CsrfCookie,
            BuildCookieOptions(httpOnly: false, hostEnvironment, expires: null));
        Response.Cookies.Delete(
            AuthCookieNames.AntiforgeryCookie,
            BuildCookieOptions(httpOnly: true, hostEnvironment, expires: null));
    }

    private CookieOptions BuildCookieOptions(
        bool httpOnly,
        IHostEnvironment? hostEnvironment,
        DateTimeOffset? expires)
    {
        var allowHttpCookies = hostEnvironment is not null
            && (hostEnvironment.IsDevelopment() || hostEnvironment.IsEnvironment("Testing"));
        var isHttps = HttpContext?.Request?.IsHttps ?? false;

        return new CookieOptions
        {
            HttpOnly = httpOnly,
            Secure = !allowHttpCookies || isHttps,
            SameSite = allowHttpCookies ? SameSiteMode.Lax : SameSiteMode.None,
            Path = "/",
            Expires = expires
        };
    }
}

public sealed record LoginRequest(
    [param: Required, EmailAddress, MaxLength(320)] string Email,
    [param: Required] string Password,
    [param: Required] string Role,
    bool RememberMe = false);

public sealed record CsrfTokenResponse(string CsrfToken);

public sealed record AuthUserResponse(Guid Id, string Name, string Email, string Role, Guid? ZoneId);

public sealed record AuthErrorResponse(string ErrorCode, string Message);
