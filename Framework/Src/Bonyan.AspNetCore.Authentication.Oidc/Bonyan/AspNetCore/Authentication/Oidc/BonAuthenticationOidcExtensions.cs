using Bonyan.Modularity;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.AspNetCore.Authentication.Oidc;

public static class BonAuthenticationOidcExtensions
{
    public static void ConfigureOidcAuthentication(
        this BonPreConfigurationContext context,
        Action<BonAuthenticationOidcOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(configure);

        context.Services.PreConfigure(configure);
    }

    public static void ConfigureOidcAuthentication(
        this BonPreConfigurationContext context,
        string authority,
        string clientId,
        string? clientSecret = null,
        params string[] scopes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authority);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);

        context.ConfigureOidcAuthentication(options =>
        {
            options.Authority = authority;
            options.ClientId = clientId;
            options.ClientSecret = clientSecret ?? string.Empty;

            foreach (var scope in scopes.Where(scope => !string.IsNullOrWhiteSpace(scope)))
            {
                options.Scopes.Add(scope);
            }
        });
    }
}
