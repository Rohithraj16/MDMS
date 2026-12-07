namespace MDMS.Application.Authentication;

public interface IAuthService
{
    Task<LoginResult> LoginAsync(
        string email,
        string password,
        string? role = null,
        bool rememberMe = false,
        CancellationToken cancellationToken = default);

    Task<AuthUserDto?> GetCurrentUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}
