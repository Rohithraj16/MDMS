using System.ComponentModel.DataAnnotations;
using MDMS.API.Security;
using MDMS.Application.Access;
using MDMS.Application.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
[Route("api/profile")]
public sealed class ProfileController(
    IAccountService accountService,
    IPasswordWorkflowService passwordWorkflowService,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ProfileDetails), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AuthErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ProfileDetails>> GetProfile(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not Guid userId)
        {
            return Unauthorized(new AuthErrorResponse("AUTH_INVALID_TOKEN", "The access token is invalid."));
        }

        var result = await accountService.GetProfileAsync(userId, cancellationToken);
        return result.Code switch
        {
            AccountOperationCode.Success => Ok(result.Profile),
            AccountOperationCode.InactiveUser => Unauthorized(new AuthErrorResponse(
                "AUTH_ACCOUNT_DEACTIVATED", "This account has been deactivated.")),
            _ => NotFound(new AuthErrorResponse("AUTH_USER_NOT_FOUND", "The account could not be found."))
        };
    }

    [HttpPut]
    [ProducesResponseType(typeof(ProfileDetails), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AuthErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ProfileDetails>> UpdateProfile(
        [FromBody] UpdateProfileRequest request,
        CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not Guid userId)
        {
            return Unauthorized(new AuthErrorResponse("AUTH_INVALID_TOKEN", "The access token is invalid."));
        }

        var result = await accountService.UpdateProfileAsync(
            userId,
            request.Name,
            request.Email,
            request.Phone,
            cancellationToken);
        return result.Code switch
        {
            AccountOperationCode.Success => Ok(result.Profile),
            AccountOperationCode.EmailAlreadyInUse => Conflict(new AuthErrorResponse(
                "PROFILE_EMAIL_IN_USE", "That email address is already associated with another account.")),
            AccountOperationCode.InactiveUser => Unauthorized(new AuthErrorResponse(
                "AUTH_ACCOUNT_DEACTIVATED", "This account has been deactivated.")),
            _ => NotFound(new AuthErrorResponse("AUTH_USER_NOT_FOUND", "The account could not be found."))
        };
    }

    [HttpPost("change-password")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AuthErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not Guid userId)
        {
            return Unauthorized(new AuthErrorResponse("AUTH_INVALID_TOKEN", "The access token is invalid."));
        }

        var result = await passwordWorkflowService.ChangePasswordAsync(
            userId,
            request.CurrentPassword,
            request.NewPassword,
            cancellationToken);
        return this.ToActionResult(result, "Password changed successfully.");
    }
}

public sealed record UpdateProfileRequest(
    [property: Required, MinLength(1), MaxLength(200)] string Name,
    [property: Required, EmailAddress, MaxLength(320)] string Email,
    [property: Required, MaxLength(32)] string Phone);
