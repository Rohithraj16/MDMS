using System.ComponentModel.DataAnnotations;
using MDMS.API.Validation;
using MDMS.API.Security;
using MDMS.Application.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class PasswordResetController(
    IPasswordWorkflowService passwordWorkflowService,
    PasswordRecoveryEmailRateLimiter emailRateLimiter) : ControllerBase
{
    private const string GenericForgotPasswordMessage =
        "If an account exists for this email, a reset link has been sent.";

    [AllowAnonymous]
    [EnableRateLimiting("auth-password-recovery")]
    [HttpPost("forgot-password")]
    [ProducesResponseType(typeof(ForgotPasswordResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<ForgotPasswordResponse>> ForgotPassword(
        [FromBody] ForgotPasswordRequest request,
        CancellationToken cancellationToken)
    {
        if (!emailRateLimiter.IsAllowed(request.Email))
            return Ok(new ForgotPasswordResponse(GenericForgotPasswordMessage));
        await passwordWorkflowService.RequestPasswordResetAsync(request.Email, cancellationToken);
        return Ok(new ForgotPasswordResponse(GenericForgotPasswordMessage));
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth-password-recovery")]
    [HttpPost("reset-password")]
    [ProducesResponseType(StatusCodes.Status200OK)]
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

public sealed record ResetPasswordRequest(
    [param: Required] string Token,
    [param: Required, PasswordRequirements] string NewPassword);

public sealed record SetupAccountRequest(
    [param: Required, EmailAddress, MaxLength(320)] string Email,
    [param: Required] string Token,
    [param: Required, PasswordRequirements] string NewPassword);
