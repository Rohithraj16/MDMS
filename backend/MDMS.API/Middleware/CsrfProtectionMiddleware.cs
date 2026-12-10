using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Middleware;

public sealed class CsrfProtectionMiddleware(RequestDelegate next)
{
    private static readonly HashSet<string> UnsafeMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        HttpMethods.Post,
        HttpMethods.Put,
        HttpMethods.Patch,
        HttpMethods.Delete
    };

    public async Task InvokeAsync(HttpContext context, IAntiforgery antiforgery)
    {
        if (ShouldValidateAntiforgery(context))
        {
            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Forbidden",
                    Detail = "Invalid or missing CSRF token.",
                    Instance = context.Request.Path
                };
                problem.Extensions["traceId"] = context.TraceIdentifier;
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/problem+json";
                await context.Response.WriteAsJsonAsync(problem, context.RequestAborted);
                return;
            }
        }

        await next(context);
    }

    private static bool ShouldValidateAntiforgery(HttpContext context)
    {
        if (!UnsafeMethods.Contains(context.Request.Method))
            return false;

        if (!context.Request.Cookies.ContainsKey(AuthCookieNames.SessionCookie))
            return false;

        if (HasBearerAuthorization(context.Request))
            return false;

        // Unauthenticated [AllowAnonymous] endpoints (login, forgot-password, reset-password, etc.)
        // do not consume the session cookie and must not fail when a stale session cookie exists.
        // Logout clears the session cookie, so it remains CSRF-protected.
        if (IsAnonymousNonCookieEndpoint(context))
            return false;

        return true;
    }

    private static bool HasBearerAuthorization(HttpRequest request)
    {
        var authHeader = request.Headers.Authorization.ToString();
        return authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(authHeader["Bearer ".Length..]);
    }

    private static bool IsAnonymousNonCookieEndpoint(HttpContext context)
    {
        var endpoint = context.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<IAllowAnonymous>() is null)
            return false;

        return !context.Request.Path.Equals("/api/auth/logout", StringComparison.OrdinalIgnoreCase);
    }
}

public static class AuthCookieNames
{
    public const string SessionCookie = "mdms_auth";
    public const string AntiforgeryCookie = ".MDMS.Antiforgery";
    public const string CsrfCookie = "XSRF-TOKEN";
    public const string CsrfHeader = "X-CSRF-TOKEN";
}
