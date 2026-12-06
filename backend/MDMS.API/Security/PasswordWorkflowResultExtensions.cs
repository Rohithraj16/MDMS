using MDMS.Application.Accounts;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Security;

public static class PasswordWorkflowResultExtensions
{
    public static IActionResult ToActionResult(
        this ControllerBase controller,
        PasswordWorkflowResult result,
        string successMessage) =>
        result.Status switch
        {
            PasswordWorkflowStatus.Success => controller.Ok(new { message = successMessage }),
            PasswordWorkflowStatus.InvalidToken => controller.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid password token",
                detail: "The token is invalid, expired, or has already been used."),
            PasswordWorkflowStatus.UserNotFound => controller.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Account not found",
                detail: "No account exists for the supplied email address."),
            PasswordWorkflowStatus.AccountInactive => controller.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Account deactivated",
                detail: "This account has been deactivated."),
            PasswordWorkflowStatus.AccountAlreadySetup => controller.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Account already set up",
                detail: "This account already has a password. Use password reset if needed."),
            PasswordWorkflowStatus.CurrentPasswordIncorrect => controller.ValidationProblem(
                new Dictionary<string, string[]>
                {
                    ["currentPassword"] = ["The current password is incorrect."]
                },
                title: "Password change failed.",
                statusCode: StatusCodes.Status400BadRequest),
            PasswordWorkflowStatus.PasswordPolicyFailed => controller.ValidationProblem(
                new Dictionary<string, string[]>
                {
                    ["newPassword"] = result.Errors.Count > 0
                        ? result.Errors.ToArray()
                        : ["The password does not meet the required policy."]
                },
                title: "Password does not meet the requirements.",
                statusCode: StatusCodes.Status400BadRequest),
            _ => controller.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Password operation failed",
                detail: result.Errors.Count > 0
                    ? string.Join(" ", result.Errors)
                    : "The password operation could not be completed.")
        };
}
