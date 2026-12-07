using Bonyan.Modularity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.AspNetCore.Authentication.Jwt;

public static class BonAuthenticationJwtExtensions
{
    public static void ConfigureJwtAuthentication(
        this BonConfigurationContext context,
        Action<BonAuthenticationJwtOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(configure);

        context.Services.PreConfigure(configure);
    }

    public static void ConfigureJwtAuthenticationWithAuthority(
        this BonConfigurationContext context,
        string authority,
        string audience,
        string authenticationScheme = JwtBearerDefaults.AuthenticationScheme)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authority);
        ArgumentException.ThrowIfNullOrWhiteSpace(audience);

        context.ConfigureJwtAuthentication(options =>
        {
            options.AuthenticationScheme = authenticationScheme;
            options.Authority = authority;
            options.Audience = audience;
            options.SecretKey = string.Empty;
        });
    }

    public static void ConfigureJwtAuthenticationWithSecret(
        this BonConfigurationContext context,
        string secretKey,
        string issuer,
        string audience,
        string authenticationScheme = JwtBearerDefaults.AuthenticationScheme)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secretKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(issuer);
        ArgumentException.ThrowIfNullOrWhiteSpace(audience);

        context.ConfigureJwtAuthentication(options =>
        {
            options.AuthenticationScheme = authenticationScheme;
            options.SecretKey = secretKey;
            options.Issuer = issuer;
            options.Audience = audience;
            options.Authority = string.Empty;
            options.MetadataAddress = string.Empty;
        });
    }
}
