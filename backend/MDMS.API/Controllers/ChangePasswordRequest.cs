using System.ComponentModel.DataAnnotations;
using MDMS.API.Validation;

namespace MDMS.API.Controllers;

public sealed record ChangePasswordRequest(
    [property: Required] string CurrentPassword,
    [property: Required, PasswordRequirements] string NewPassword);
