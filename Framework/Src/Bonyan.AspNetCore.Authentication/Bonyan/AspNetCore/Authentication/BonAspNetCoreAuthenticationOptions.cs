namespace Bonyan.AspNetCore.Authentication;

/// <summary>
/// Controls the common ASP.NET Core authentication pipeline owned by Bonyan.
/// Scheme-specific settings belong to the Cookie, JWT and OIDC packages.
/// </summary>
public sealed class BonAspNetCoreAuthenticationOptions
{
    public bool UseAuthenticationMiddleware { get; set; } = true;

    public bool MapClaimsToBonyanClaimTypes { get; set; } = true;

    public bool UseAuthorizationMiddleware { get; set; } = true;
}
