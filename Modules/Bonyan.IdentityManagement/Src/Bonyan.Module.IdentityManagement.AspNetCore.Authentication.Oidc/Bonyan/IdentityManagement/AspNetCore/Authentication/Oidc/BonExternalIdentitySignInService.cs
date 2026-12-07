using Bonyan.IdentityManagement.Domain.Users;
using Bonyan.IdentityManagement.Domain.Users.DomainEvents;
using Bonyan.IdentityManagement.Domain.Users.DomainServices;
using Bonyan.UnitOfWork;
using Bonyan.UserManagement.Domain.Users.ValueObjects;

namespace Bonyan.IdentityManagement.AspNetCore.Authentication.Oidc;

public sealed class BonExternalIdentitySignInService(
    IBonIdentityUserManager userManager,
    IBonUnitOfWorkManager unitOfWorkManager) : IBonExternalIdentitySignInService
{
    public async Task<BonExternalIdentitySignInResult> SignInAsync(
        BonExternalIdentityUserInfo externalUser,
        CancellationToken cancellationToken = default)
    {
        Validate(externalUser);
        cancellationToken.ThrowIfCancellationRequested();

        var provider = NormalizeProvider(externalUser.Provider);
        var tokenType = $"external-login:{provider}";
        var externalKey = $"{externalUser.Issuer.Trim().TrimEnd('/')}|{externalUser.Subject.Trim()}";

        using var unitOfWork = unitOfWorkManager.Begin();
        var linked = await userManager.FindByTokenAsync(tokenType, externalKey);
        BonIdentityUser user;
        var isNewUser = false;

        if (linked.IsSuccess && linked.Value != null)
        {
            user = linked.Value;
            if (externalUser.SynchronizeUserName &&
                !string.Equals(user.UserName, externalUser.UserName, StringComparison.Ordinal))
            {
                await EnsureUserNameIsAvailableAsync(user, externalUser.UserName);
                user.UpdateProfile(externalUser.UserName, user.Email, user.PhoneNumber);
                (await userManager.UpdateAsync(user)).EnsureSuccess();
            }
        }
        else
        {
            await EnsureUserNameIsAvailableAsync(null, externalUser.UserName);
            user = new BonIdentityUser(
                BonUserId.NewId(),
                externalUser.UserName.Trim(),
                new UserProfile(
                    externalUser.FirstName.Trim(),
                    externalUser.LastName.Trim(),
                    externalUser.DisplayName?.Trim(),
                    nationalCode: NullIfWhiteSpace(externalUser.NationalCode)));

            var created = await userManager.CreateAsync(user);
            created.EnsureSuccess();
            user = created.Value;

            var linkedResult = await userManager.SetTokenAsync(user, tokenType, externalKey);
            linkedResult.EnsureSuccess();
            isNewUser = true;
        }

        unitOfWork.EnqueueLocalEvent(
            BonIdentityUserSignedInDomainEvent.Create(user, provider));
        await unitOfWork.CompleteAsync(cancellationToken);

        return new BonExternalIdentitySignInResult(user, isNewUser, provider);
    }

    private async Task EnsureUserNameIsAvailableAsync(
        BonIdentityUser? currentUser,
        string userName)
    {
        var existing = await userManager.FindByUserNameAsync(userName.Trim());
        if (existing.IsSuccess && existing.Value != null &&
            (currentUser == null || !existing.Value.Id.Equals(currentUser.Id)))
        {
            throw new InvalidOperationException(
                "The external user name is already assigned to another account. " +
                "Automatic account linking was refused.");
        }
    }

    private static void Validate(BonExternalIdentityUserInfo externalUser)
    {
        ArgumentNullException.ThrowIfNull(externalUser);
        ArgumentException.ThrowIfNullOrWhiteSpace(externalUser.Provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(externalUser.Issuer);
        ArgumentException.ThrowIfNullOrWhiteSpace(externalUser.Subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(externalUser.UserName);
        ArgumentException.ThrowIfNullOrWhiteSpace(externalUser.FirstName);
        ArgumentException.ThrowIfNullOrWhiteSpace(externalUser.LastName);

        if (!Uri.TryCreate(externalUser.Issuer, UriKind.Absolute, out var issuer) ||
            (issuer.Scheme != Uri.UriSchemeHttps && issuer.Scheme != Uri.UriSchemeHttp))
        {
            throw new InvalidOperationException("The external issuer must be an absolute HTTP(S) URI.");
        }
    }

    private static string NormalizeProvider(string provider)
    {
        var normalized = provider.Trim().ToLowerInvariant();
        if (normalized.Any(character =>
                !char.IsLetterOrDigit(character) && character is not '-' and not '_' and not '.'))
        {
            throw new InvalidOperationException(
                "The external provider name may only contain letters, digits, '-', '_' and '.'.");
        }

        return normalized;
    }

    private static string? NullIfWhiteSpace(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
