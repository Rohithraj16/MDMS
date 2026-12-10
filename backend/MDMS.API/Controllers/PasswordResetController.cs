using System.ComponentModel.DataAnnotations;
using MDMS.API.Security;
using MDMS.API.Validation;
using MDMS.Application.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class PasswordResetController(
    IPasswordWorkflowService passwordWorkflowService,
    IForgotPasswordEmailRateLimiter? emailRateLimiter = null) : ControllerBase
{
    private const string GenericForgotPasswordMessage =
        "If an account exists for this email, a reset link has been sent.";

    [AllowAnonymous]
    [EnableRateLimiting("ForgotPassword")]
    [HttpPost("forgot-password")]
    [ProducesResponseType(typeof(ForgotPasswordResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<ForgotPasswordResponse>> ForgotPassword(
        [FromBody] ForgotPasswordRequest request,
        CancellationToken cancellationToken)
    {
        if (emailRateLimiter is not null && !emailRateLimiter.TryAcquire(request.Email))
        {
            return StatusCode(
                StatusCodes.Status429TooManyRequests,
                new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = "Too many requests",
                    Detail = "Too many password reset requests. Please try again later.",
                    Instance = HttpContext?.Request.Path
                });
        }

        await passwordWorkflowService.RequestPasswordResetAsync(request.Email, cancellationToken);
        return Ok(new ForgotPasswordResponse(GenericForgotPasswordMessage));
    }

    [AllowAnonymous]
    [HttpPost("validate-reset-token")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ValidateResetToken(
        [FromBody] ValidateResetTokenRequest request,
        CancellationToken cancellationToken)
    {
        var isValid = await passwordWorkflowService.ValidatePasswordResetTokenAsync(
            request.Token,
            cancellationToken);
        if (!isValid)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid password token",
                detail: "The reset link is invalid, expired, or has already been used.");
        }

        return Ok(new { valid = true });
    }

    [AllowAnonymous]
    [HttpPost("reset-password")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var result = await passwordWorkflowService.ResetPasswordAsync(
            request.Token,
            request.NewPassword,
            cancellationToken);
        return this.ToActionResult(result, "Password reset successfully.");
    }

    [AllowAnonymous]
    [HttpPost("setup-account")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetupAccount(
        [FromBody] SetupAccountRequest request,
        CancellationToken cancellationToken)
    {
        var result = await passwordWorkflowService.CompleteAccountSetupAsync(
            request.Email,
            request.Token,
            request.NewPassword,
            cancellationToken);
        return this.ToActionResult(result, "Account setup completed successfully.");
    }
}

public sealed record ForgotPasswordRequest(
    [param: Required, EmailAddress, MaxLength(320)] string Email);

public sealed record ForgotPasswordResponse(string Message);

public sealed record ValidateResetTokenRequest(
    [param: Required] string Token);

public sealed record ResetPasswordRequest(
    [param: Required] string Token,
    [param: Required, PasswordRequirements] string NewPassword,
    string? Email = null);

public sealed record SetupAccountRequest(
    [param: Required, EmailAddress, MaxLength(320)] string Email,
    [param: Required] string Token,
    [param: Required, PasswordRequirements] string NewPassword);
