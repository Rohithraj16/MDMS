using System.ComponentModel.DataAnnotations;
using MDMS.API.Validation;

namespace MDMS.API.Controllers;

public sealed record ChangePasswordRequest(
    [param: Required] string CurrentPassword,
    [param: Required, PasswordRequirements] string NewPassword);
