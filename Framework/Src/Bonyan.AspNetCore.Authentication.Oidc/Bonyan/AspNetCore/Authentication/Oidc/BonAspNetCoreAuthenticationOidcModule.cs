using Bonyan.AspNetCore.Authentication.Cookie;
using Bonyan.Modularity;
using Bonyan.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth.Claims;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Bonyan.AspNetCore.Authentication.Oidc;

public class BonAspNetCoreAuthenticationOidcModule : BonWebModule
{
    public BonAspNetCoreAuthenticationOidcModule()
    {
        DependOn<BonAspNetCoreAuthenticationCookieModule>();
    }

    public override ValueTask OnPreConfigureAsync(
        BonPreConfigurationContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        context.Services.PreConfigure<AuthenticationBuilder>(builder =>
        {
            var oidc = new BonAuthenticationOidcOptions();
            context.Services.ExecutePreConfiguredActions(oidc);
            context.Services.AddSingleton(oidc);

            if (!oidc.Enabled)
            {
                return;
            }

            Validate(oidc);

            builder.Services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultScheme ??= oidc.SignInScheme;
                options.DefaultAuthenticateScheme ??= oidc.SignInScheme;
                options.DefaultSignInScheme ??= oidc.SignInScheme;

                if (oidc.SetAsDefaultChallengeScheme)
                {
                    options.DefaultChallengeScheme = oidc.AuthenticationScheme;
                }

                if (oidc.SetAsDefaultSignOutScheme)
                {
                    options.DefaultSignOutScheme = oidc.AuthenticationScheme;
                }
            });

            builder.AddOpenIdConnect(
                oidc.AuthenticationScheme,
                oidc.DisplayName,
                options => Configure(options, oidc));
        });

        return base.OnPreConfigureAsync(context, cancellationToken);
    }

    private static void Configure(OpenIdConnectOptions options, BonAuthenticationOidcOptions oidc)
    {
        options.SignInScheme = oidc.SignInScheme;
        options.Authority = NullIfWhiteSpace(oidc.Authority);
        options.MetadataAddress = NullIfWhiteSpace(oidc.MetadataAddress);
        options.ClientId = oidc.ClientId;
        options.ClientSecret = NullIfWhiteSpace(oidc.ClientSecret);
        options.CallbackPath = oidc.CallbackPath;
        options.SignedOutCallbackPath = oidc.SignedOutCallbackPath;
        options.RemoteSignOutPath = oidc.RemoteSignOutPath;
        options.ResponseType = oidc.ResponseType;
        options.UsePkce = oidc.UsePkce;
        options.RequireHttpsMetadata = oidc.RequireHttpsMetadata;
        options.SaveTokens = oidc.SaveTokens;
        options.GetClaimsFromUserInfoEndpoint = oidc.GetClaimsFromUserInfoEndpoint;
        options.MapInboundClaims = oidc.MapInboundClaims;
        options.UseTokenLifetime = oidc.UseTokenLifetime;

        options.Scope.Clear();
        foreach (var scope in oidc.Scopes)
        {
            options.Scope.Add(scope);
        }

        foreach (var mapping in oidc.ClaimMappings)
        {
            options.ClaimActions.MapUniqueJsonKey(mapping.Value, mapping.Key);
        }

        options.TokenValidationParameters = new TokenValidationParameters
        {
            NameClaimType = BonClaimTypes.UserName,
            RoleClaimType = BonClaimTypes.Role
        };

        oidc.ConfigureOpenIdConnect?.Invoke(options);
    }

    private static void Validate(BonAuthenticationOidcOptions oidc)
    {
        if (string.IsNullOrWhiteSpace(oidc.AuthenticationScheme))
        {
            throw new InvalidOperationException("OIDC authentication requires a non-empty authentication scheme.");
        }

        if (string.IsNullOrWhiteSpace(oidc.SignInScheme))
        {
            throw new InvalidOperationException("OIDC authentication requires a cookie sign-in scheme.");
        }

        if (string.IsNullOrWhiteSpace(oidc.Authority) &&
            string.IsNullOrWhiteSpace(oidc.MetadataAddress))
        {
            throw new InvalidOperationException(
                "OIDC authentication requires Authority or MetadataAddress.");
        }

        if (string.IsNullOrWhiteSpace(oidc.ClientId))
        {
            throw new InvalidOperationException("OIDC authentication requires ClientId.");
        }

        if (!oidc.CallbackPath.HasValue || !oidc.CallbackPath.Value!.StartsWith('/'))
        {
            throw new InvalidOperationException("OIDC CallbackPath must be an absolute application path beginning with '/'.");
        }

        if (!oidc.Scopes.Contains("openid"))
        {
            throw new InvalidOperationException("OIDC authentication requires the 'openid' scope.");
        }
    }

    private static string? NullIfWhiteSpace(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
