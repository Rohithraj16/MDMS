using System.Security.Cryptography;

namespace MDMS.Application.Security;

public static class PasswordGenerator
{
    private const string Lowercase = "abcdefghijkmnopqrstuvwxyz";
    private const string Uppercase = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Digits = "23456789";
    private const string Symbols = "!#$%&()*+,-./:;<=>?@[]^_{|}~";
    private const string AllCharacters = Lowercase + Uppercase + Digits + Symbols;

    public static string GenerateTemporaryPassword(int length = 24)
    {
        if (length < 16)
        {
            throw new ArgumentOutOfRangeException(nameof(length), "Temporary passwords must be at least 16 characters.");
        }

        var password = new char[length];
        password[0] = Pick(Lowercase);
        password[1] = Pick(Uppercase);
        password[2] = Pick(Digits);
        password[3] = Pick(Symbols);
        for (var index = 4; index < password.Length; index++)
        {
            password[index] = Pick(AllCharacters);
        }

        for (var index = password.Length - 1; index > 0; index--)
        {
            var swapIndex = RandomNumberGenerator.GetInt32(index + 1);
            (password[index], password[swapIndex]) = (password[swapIndex], password[index]);
        }

        return new string(password);
    }

    private static char Pick(string characters) =>
        characters[RandomNumberGenerator.GetInt32(characters.Length)];
}
