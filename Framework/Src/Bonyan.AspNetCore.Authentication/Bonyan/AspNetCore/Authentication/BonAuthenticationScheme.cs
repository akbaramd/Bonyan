namespace Bonyan.AspNetCore.Authentication;

[Obsolete("Configure the concrete Cookie, JWT or OIDC scheme options instead. Hybrid routing requires an explicit ASP.NET Core policy scheme.")]
public enum BonAuthenticationScheme
{
    Cookie,
    Jwt,
    Hybrid
}
