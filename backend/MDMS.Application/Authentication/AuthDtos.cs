namespace MDMS.Application.Authentication;

public sealed record LoginResponse(
    string Token,
    DateTimeOffset ExpiresAtUtc,
    string Role,
    Guid? ZoneId,
    string DisplayName);

public sealed record AuthUserDto(Guid Id, string Name, string Email, string Role, Guid? ZoneId);

public enum LoginResultCode
{
    Success,
    InvalidCredentials,
    AccountDeactivated,
    AccountNotConfigured
}

public sealed record LoginResult(LoginResultCode Code, LoginResponse? Response = null);
