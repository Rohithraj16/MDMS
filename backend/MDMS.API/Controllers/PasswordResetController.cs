using System.ComponentModel.DataAnnotations;
using MDMS.API.Validation;
using MDMS.Application.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class PasswordResetController(IAccountService accountService) : ControllerBase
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
        await accountService.RequestPasswordResetAsync(request.Email, cancellationToken);
        return Ok(new ForgotPasswordResponse(GenericForgotPasswordMessage));
    }

    [AllowAnonymous]
    [HttpGet("reset-password/validate")]
    [ProducesResponseType(typeof(ResetPasswordValidationResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<ResetPasswordValidationResponse>> ValidateResetToken(
        [FromQuery, Required] string token,
        CancellationToken cancellationToken)
    {
        var status = await accountService.ValidatePasswordResetTokenAsync(token, cancellationToken);
        return Ok(new ResetPasswordValidationResponse(
            status == PasswordResetTokenStatus.Valid,
            status.ToString().ToLowerInvariant()));
    }

    [AllowAnonymous]
    [HttpPost("reset-password")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AuthErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var result = await accountService.ResetPasswordAsync(
            request.Token,
            request.NewPassword,
            cancellationToken);
        return result.Code switch
        {
            AccountOperationCode.Success => Ok(new { message = "Password reset successfully." }),
            AccountOperationCode.InvalidToken => BadRequest(new AuthErrorResponse(
                "AUTH_RESET_TOKEN_INVALID", "The password reset token is invalid.")),
            AccountOperationCode.ExpiredToken => BadRequest(new AuthErrorResponse(
                "AUTH_RESET_TOKEN_EXPIRED", "The password reset token has expired.")),
            AccountOperationCode.UsedToken => BadRequest(new AuthErrorResponse(
                "AUTH_RESET_TOKEN_USED", "The password reset token has already been used.")),
            AccountOperationCode.InactiveUser => BadRequest(new AuthErrorResponse(
                "AUTH_ACCOUNT_DEACTIVATED", "This account has been deactivated.")),
            AccountOperationCode.InvalidPassword => BadRequest(new AuthErrorResponse(
                "AUTH_PASSWORD_INVALID", "Password must be at least 8 characters and no more than 72 UTF-8 bytes.")),
            _ => BadRequest(new AuthErrorResponse(
                "AUTH_RESET_FAILED", "The password could not be reset."))
        };
    }
}

public sealed record ForgotPasswordRequest(
    [property: Required, EmailAddress, MaxLength(320)] string Email);

public sealed record ForgotPasswordResponse(string Message);

public sealed record ResetPasswordValidationResponse(bool IsValid, string Status);

public sealed record ResetPasswordRequest(
    [property: Required] string Token,
    [property: Required, PasswordRequirements] string NewPassword);
