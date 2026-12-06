using System.ComponentModel.DataAnnotations;
using MDMS.API.Validation;
using MDMS.API.Security;
using MDMS.Application.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class PasswordResetController(IPasswordWorkflowService passwordWorkflowService) : ControllerBase
{
    private const string GenericForgotPasswordMessage =
        "If an active account exists for that email, password reset instructions will be sent.";

    [AllowAnonymous]
    [HttpPost("forgot-password")]
    [ProducesResponseType(typeof(ForgotPasswordResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<ForgotPasswordResponse>> ForgotPassword(
        [FromBody] ForgotPasswordRequest request,
        CancellationToken cancellationToken)
    {
        await passwordWorkflowService.RequestPasswordResetAsync(request.Email, cancellationToken);
        return Ok(new ForgotPasswordResponse(GenericForgotPasswordMessage));
    }

    [AllowAnonymous]
    [HttpPost("reset-password")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var result = await passwordWorkflowService.ResetPasswordAsync(
            request.Email,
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
    [property: Required, EmailAddress, MaxLength(320)] string Email);

public sealed record ForgotPasswordResponse(string Message);

public sealed record ResetPasswordRequest(
    [property: Required, EmailAddress, MaxLength(320)] string Email,
    [property: Required] string Token,
    [property: Required, PasswordRequirements] string NewPassword);

public sealed record SetupAccountRequest(
    [property: Required, EmailAddress, MaxLength(320)] string Email,
    [property: Required] string Token,
    [property: Required, PasswordRequirements] string NewPassword);
