using Bonyan.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Bonyan.AspNetCore.Authentication.Oidc;

/// <summary>
/// Configures Bonyan as an interactive OpenID Connect client. Identity user
/// provisioning and external-account linking intentionally belong to a higher layer.
/// </summary>
public sealed class BonAuthenticationOidcOptions
{
    public BonAuthenticationOidcOptions()
    {
        Scopes.Add("openid");
        Scopes.Add("profile");

        ClaimMappings["sub"] = BonClaimTypes.UserId;
        ClaimMappings["name"] = BonClaimTypes.UserName;
        ClaimMappings["given_name"] = BonClaimTypes.Name;
        ClaimMappings["family_name"] = BonClaimTypes.SurName;
        ClaimMappings["email"] = BonClaimTypes.Email;
        ClaimMappings["phone_number"] = BonClaimTypes.PhoneNumber;
        ClaimMappings["picture"] = BonClaimTypes.Picture;
        ClaimMappings["role"] = BonClaimTypes.Role;
    }

    public bool Enabled { get; set; } = true;
    public string AuthenticationScheme { get; set; } = BonAuthenticationOidcDefaults.AuthenticationScheme;
    public string DisplayName { get; set; } = BonAuthenticationOidcDefaults.DisplayName;
    public string SignInScheme { get; set; } = CookieAuthenticationDefaults.AuthenticationScheme;
    public bool SetAsDefaultChallengeScheme { get; set; } = true;
    public bool SetAsDefaultSignOutScheme { get; set; }

    public string Authority { get; set; } = string.Empty;
    public string MetadataAddress { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;

    public PathString CallbackPath { get; set; } = new("/signin-oidc");
    public PathString SignedOutCallbackPath { get; set; } = new("/signout-callback-oidc");
    public PathString RemoteSignOutPath { get; set; } = new("/signout-oidc");

    public string ResponseType { get; set; } = OpenIdConnectResponseType.Code;
    public bool UsePkce { get; set; } = true;
    public bool RequireHttpsMetadata { get; set; } = true;
    public bool SaveTokens { get; set; }
    public bool GetClaimsFromUserInfoEndpoint { get; set; } = true;
    public bool MapInboundClaims { get; set; }
    public bool UseTokenLifetime { get; set; }

    public ISet<string> Scopes { get; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// Maps JSON claim names from the provider to Bonyan's canonical claim types.
    /// Remove or replace entries for provider-specific contracts.
    /// </summary>
    public IDictionary<string, string> ClaimMappings { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// Applies advanced native handler settings after Bonyan defaults.
    /// Events, correlation cookies, nonce handling and provider quirks belong here.
    /// </summary>
    public Action<OpenIdConnectOptions>? ConfigureOpenIdConnect { get; set; }
}
