using MDMS.Application.Security;
using MDMS.Infrastructure.Email;
using Xunit;

namespace MDMS.Tests;

public sealed class PasswordGeneratorTests
{
    [Fact]
    public void GenerateTemporaryPassword_ReturnsRequestedLengthAndCharacterVariety()
    {
        var password = PasswordGenerator.GenerateTemporaryPassword(32);

        Assert.Equal(32, password.Length);
        Assert.Contains(password, char.IsLower);
        Assert.Contains(password, char.IsUpper);
        Assert.Contains(password, char.IsDigit);
        Assert.Contains(password, character => !char.IsLetterOrDigit(character));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    public void GenerateTemporaryPassword_RejectsLengthsBelowMinimum(int length)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => PasswordGenerator.GenerateTemporaryPassword(length));
    }

    [Fact]
    public void SmtpSettings_RejectIncompleteConfiguration()
    {
        var settings = new SmtpEmailSettings
        {
            Host = "smtp.ethereal.email",
            Port = 587,
            Username = "test-user"
        };

        Assert.Throws<InvalidOperationException>(settings.Validate);
    }
}
