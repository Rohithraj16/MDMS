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
    ICurrentUser currentUser,
    IProfileChangeService? profileChangeService = null) : ControllerBase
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

    [HttpGet("requests")]
    [ProducesResponseType(typeof(IReadOnlyList<ProfileChangeRequestDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AuthErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<ProfileChangeRequestDto>>> GetMyRequests(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not Guid userId)
        {
            return Unauthorized(new AuthErrorResponse("AUTH_INVALID_TOKEN", "The access token is invalid."));
        }

        if (profileChangeService is null)
            return Ok(Array.Empty<ProfileChangeRequestDto>());

        return Ok(await profileChangeService.GetMyRequestsAsync(userId, cancellationToken));
    }

    [HttpPut]
    [ProducesResponseType(typeof(ProfileUpdateResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AuthErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(AuthErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProfileUpdateResponseDto>> UpdateProfile(
        [FromBody] UpdateProfileRequest request,
        CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not Guid userId)
        {
            return Unauthorized(new AuthErrorResponse("AUTH_INVALID_TOKEN", "The access token is invalid."));
        }

        if (profileChangeService is null)
        {
            var fallback = await accountService.UpdateProfileAsync(userId, request.Name, request.Email, request.Phone, cancellationToken);
            return fallback.Code switch
            {
                AccountOperationCode.Success when fallback.Profile is not null => Ok(new ProfileUpdateResponseDto(
                    fallback.Profile.Id,
                    fallback.Profile.Name,
                    fallback.Profile.Email,
                    fallback.Profile.Phone,
                    false,
                    "Profile updated successfully.")),
                AccountOperationCode.EmailAlreadyInUse => Conflict(new AuthErrorResponse(
                    "PROFILE_EMAIL_IN_USE", "That email address is already associated with another account.")),
                AccountOperationCode.InactiveUser => Unauthorized(new AuthErrorResponse(
                    "AUTH_ACCOUNT_DEACTIVATED", "This account has been deactivated.")),
                _ => NotFound(new AuthErrorResponse("AUTH_USER_NOT_FOUND", "The account could not be found."))
            };
        }

        var result = await profileChangeService.SubmitAsync(
            userId,
            new SubmitProfileChangeCommand(request.Name, request.Email, request.Phone, request.Reason),
            cancellationToken);

        return result.Outcome switch
        {
            ProfileSubmitOutcome.SuccessImmediate when result.Profile is not null => Ok(new ProfileUpdateResponseDto(
                result.Profile.Id,
                result.Profile.Name,
                result.Profile.Email,
                result.Profile.Phone,
                false,
                result.Message ?? "Profile updated successfully.")),
            ProfileSubmitOutcome.PendingApproval when result.Profile is not null => Ok(new ProfileUpdateResponseDto(
                result.Profile.Id,
                result.Profile.Name,
                result.Profile.Email,
                result.Profile.Phone,
                true,
                result.Message ?? "Profile change request submitted for administrator approval.",
                result.Request)),
            ProfileSubmitOutcome.NoChanges => BadRequest(new AuthErrorResponse(
                "PROFILE_NO_CHANGES", result.Message ?? "No profile changes were detected.")),
            ProfileSubmitOutcome.ValidationError => BadRequest(new AuthErrorResponse(
                "PROFILE_INVALID_REQUEST", result.Message ?? "One or more profile fields are invalid.")),
            ProfileSubmitOutcome.DuplicatePending => Conflict(new AuthErrorResponse(
                "PROFILE_PENDING_EXISTS", result.Message ?? "You already have a pending profile change request.")),
            ProfileSubmitOutcome.EmailAlreadyInUse => Conflict(new AuthErrorResponse(
                "PROFILE_EMAIL_IN_USE", result.Message ?? "That email address is already associated with another account.")),
            ProfileSubmitOutcome.InactiveUser => Unauthorized(new AuthErrorResponse(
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
    [Required, MinLength(1), MaxLength(200)] string Name,
    [Required, EmailAddress, MaxLength(320)] string Email,
    [Required, MaxLength(32)] string Phone,
    [MaxLength(500)] string? Reason = null);
