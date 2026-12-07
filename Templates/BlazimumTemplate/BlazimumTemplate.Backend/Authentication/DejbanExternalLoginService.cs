using System.Security.Claims;
using BlazimumTemplate.Application.Account;
using BlazimumTemplate.Application.Contracts.Account;
using Bonyan.IdentityManagement.AspNetCore.Authentication.Oidc;

namespace BlazimumTemplate.Backend.Authentication;

/// <summary>
/// Dejban-specific claim adapter. Account linking, user creation and the sign-in
/// domain event are handled by the reusable Identity/OIDC integration module.
/// </summary>
public sealed class DejbanExternalLoginService(
    IBonExternalIdentitySignInService externalIdentitySignInService,
    IAccountTokenIssuer tokenIssuer)
{
    public async Task<AccountTokenDto> SignInAsync(
        ClaimsPrincipal externalPrincipal,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(externalPrincipal);
        cancellationToken.ThrowIfCancellationRequested();

        var subject = GetRequiredClaim(externalPrincipal, "sub", ClaimTypes.NameIdentifier);
        var nationalId = GetRequiredNationalId(externalPrincipal);
        var issuer = externalPrincipal.FindFirst("iss")?.Value ??
                     "https://dejban.wa-nezam.org/";
        var firstName = FindClaim(externalPrincipal, ClaimTypes.GivenName, "given_name") ?? "Dejban";
        var lastName = FindClaim(externalPrincipal, ClaimTypes.Surname, "family_name") ?? "User";
        var displayName = FindClaim(externalPrincipal, "name", ClaimTypes.Name) ??
                          $"{firstName} {lastName}";

        var signIn = await externalIdentitySignInService.SignInAsync(
            new BonExternalIdentityUserInfo(
                Provider: "dejban",
                Issuer: issuer,
                Subject: subject,
                UserName: nationalId,
                FirstName: firstName,
                LastName: lastName,
                DisplayName: displayName,
                NationalCode: nationalId,
                SynchronizeUserName: true),
            cancellationToken);

        return await tokenIssuer.IssueAsync(signIn.User, cancellationToken);
    }

    private static string GetRequiredNationalId(ClaimsPrincipal principal)
    {
        var value = FindClaim(
            principal,
            "national_id",
            "identity.national_id",
            "nationalId") ?? throw new InvalidOperationException(
            "Dejban did not return the required national ID claim.");
        var normalized = new string(value.Where(char.IsDigit).ToArray());
        if (!IsValidIranianNationalId(normalized))
        {
            throw new InvalidOperationException("Dejban did not return a valid Iranian national ID.");
        }

        return normalized;
    }

    private static bool IsValidIranianNationalId(string nationalId)
    {
        if (nationalId.Length != 10 || nationalId.Distinct().Count() == 1)
        {
            return false;
        }

        var checksum = nationalId.Take(9)
            .Select((digit, index) => (digit - '0') * (10 - index))
            .Sum() % 11;
        var expectedCheckDigit = checksum < 2 ? checksum : 11 - checksum;
        return nationalId[9] - '0' == expectedCheckDigit;
    }

    private static string GetRequiredClaim(ClaimsPrincipal principal, params string[] claimTypes)
    {
        return FindClaim(principal, claimTypes) ?? throw new InvalidOperationException(
            "Dejban did not return the required subject claim.");
    }

    private static string? FindClaim(ClaimsPrincipal principal, params string[] claimTypes)
    {
        foreach (var claimType in claimTypes)
        {
            var value = principal.FindFirst(claimType)?.Value;
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return null;
    }
}
