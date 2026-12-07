using System.ComponentModel.DataAnnotations;
using System.Text;

namespace MDMS.API.Validation;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class PasswordRequirementsAttribute : ValidationAttribute
{
    public override bool IsValid(object? value) =>
        value is string password
        && password.Length >= 10
        && Encoding.UTF8.GetByteCount(password) <= 72;

    public override string FormatErrorMessage(string name) =>
        $"{name} must be at least 10 characters and no more than 72 UTF-8 bytes.";
}
