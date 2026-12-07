using Bonyan.IdentityManagement.Domain.Users;

namespace Bonyan.IdentityManagement.AspNetCore.Authentication.Oidc;

public sealed record BonExternalIdentitySignInResult(
    BonIdentityUser User,
    bool IsNewUser,
    string Provider);
