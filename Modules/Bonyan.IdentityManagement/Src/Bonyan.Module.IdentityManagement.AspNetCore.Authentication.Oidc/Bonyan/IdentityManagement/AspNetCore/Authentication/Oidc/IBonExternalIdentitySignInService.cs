namespace Bonyan.IdentityManagement.AspNetCore.Authentication.Oidc;

public interface IBonExternalIdentitySignInService
{
    Task<BonExternalIdentitySignInResult> SignInAsync(
        BonExternalIdentityUserInfo externalUser,
        CancellationToken cancellationToken = default);
}
