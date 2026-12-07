using Microsoft.AspNetCore.Authentication.Cookies;

namespace Bonyan.AspNetCore.Authentication.Cookie;

/// <summary>
/// Validates an authenticated cookie principal against application state, such as
/// a security stamp, revoked session, disabled user or changed permissions.
/// Implementations can reject or replace the principal through the supplied context.
/// </summary>
public interface IBonCookiePrincipalValidator
{
    Task ValidateAsync(
        CookieValidatePrincipalContext context,
        CancellationToken cancellationToken = default);
}
