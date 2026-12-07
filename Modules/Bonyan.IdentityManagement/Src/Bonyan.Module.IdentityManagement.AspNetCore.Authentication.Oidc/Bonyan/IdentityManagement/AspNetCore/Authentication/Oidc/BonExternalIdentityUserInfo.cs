namespace Bonyan.IdentityManagement.AspNetCore.Authentication.Oidc;

/// <summary>
/// Provider-neutral identity information extracted from a validated OIDC principal.
/// Provider-specific claim mapping remains in the host application.
/// </summary>
public sealed record BonExternalIdentityUserInfo(
    string Provider,
    string Issuer,
    string Subject,
    string UserName,
    string FirstName,
    string LastName,
    string? DisplayName = null,
    string? NationalCode = null,
    bool SynchronizeUserName = false);
