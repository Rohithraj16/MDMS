namespace MDMS.API.Security;

public static class AuthorizationPolicies
{
    public const string EnterpriseAdminOnly = nameof(EnterpriseAdminOnly);
    public const string ZoneAdminOrAbove = nameof(ZoneAdminOrAbove);
    public const string AnyAuthenticated = nameof(AnyAuthenticated);
}
