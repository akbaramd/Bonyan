using System.Text;
using Bonyan.Modularity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Bonyan.AspNetCore.Authentication.Jwt;

public class BonAspNetCoreAuthenticationJwtModule : BonWebModule
{
    public BonAspNetCoreAuthenticationJwtModule()
    {
        DependOn<BonAspnetCoreAuthenticationModule>();
    }

    public override ValueTask OnPreConfigureAsync(
        BonPreConfigurationContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        context.Services.PreConfigure<AuthenticationBuilder>(builder =>
        {
            var jwt = new BonAuthenticationJwtOptions();
            context.Services.ExecutePreConfiguredActions(jwt);
            context.Services.AddSingleton(jwt);

            if (!jwt.Enabled)
            {
                return;
            }

            Validate(jwt);

            if (jwt.SetAsDefaultScheme)
            {
                builder.Services.PostConfigure<AuthenticationOptions>(options =>
                {
                    options.DefaultScheme ??= jwt.AuthenticationScheme;
                    options.DefaultAuthenticateScheme ??= jwt.AuthenticationScheme;
                    options.DefaultChallengeScheme ??= jwt.AuthenticationScheme;
                });
            }

            builder.AddJwtBearer(jwt.AuthenticationScheme, options => Configure(options, jwt));
        });

        return base.OnPreConfigureAsync(context, cancellationToken);
    }

    private static void Configure(JwtBearerOptions options, BonAuthenticationJwtOptions jwt)
    {
        options.Authority = NullIfWhiteSpace(jwt.Authority);
        options.MetadataAddress = NullIfWhiteSpace(jwt.MetadataAddress);
        options.Audience = NullIfWhiteSpace(jwt.Audience);
        options.RequireHttpsMetadata = jwt.RequireHttpsMetadata;
        options.SaveToken = jwt.SaveToken;
        options.MapInboundClaims = jwt.MapInboundClaims;

        var validation = new TokenValidationParameters
        {
            ValidateIssuer = jwt.ValidateIssuer,
            ValidateAudience = jwt.ValidateAudience,
            ValidateLifetime = jwt.ValidateLifetime,
            ValidateIssuerSigningKey = jwt.ValidateIssuerSigningKey,
            ValidIssuer = NullIfWhiteSpace(jwt.Issuer),
            ValidAudience = NullIfWhiteSpace(jwt.Audience),
            ValidIssuers = jwt.ValidIssuers.Count == 0 ? null : jwt.ValidIssuers,
            ValidAudiences = jwt.ValidAudiences.Count == 0 ? null : jwt.ValidAudiences,
            NameClaimType = jwt.NameClaimType,
            RoleClaimType = jwt.RoleClaimType,
            ClockSkew = jwt.ClockSkew
        };

        if (!string.IsNullOrWhiteSpace(jwt.SecretKey))
        {
            validation.IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwt.SecretKey));
        }

        jwt.ConfigureTokenValidationParameters?.Invoke(validation);
        options.TokenValidationParameters = validation;
        jwt.ConfigureJwtBearer?.Invoke(options);
    }

    private static void Validate(BonAuthenticationJwtOptions jwt)
    {
        if (string.IsNullOrWhiteSpace(jwt.AuthenticationScheme))
        {
            throw new InvalidOperationException("JWT authentication requires a non-empty authentication scheme.");
        }

        var usesAuthority = !string.IsNullOrWhiteSpace(jwt.Authority) ||
                            !string.IsNullOrWhiteSpace(jwt.MetadataAddress);
        var usesSecret = !string.IsNullOrWhiteSpace(jwt.SecretKey);

        if (usesAuthority == usesSecret)
        {
            throw new InvalidOperationException(
                "JWT authentication must configure exactly one signing source: " +
                "Authority/MetadataAddress or SecretKey.");
        }

        if (usesSecret && Encoding.UTF8.GetByteCount(jwt.SecretKey) < 32)
        {
            throw new InvalidOperationException(
                "JWT SecretKey must contain at least 32 UTF-8 bytes for a 256-bit HMAC key.");
        }

        if (jwt.ValidateIssuer && usesSecret &&
            string.IsNullOrWhiteSpace(jwt.Issuer) && jwt.ValidIssuers.Count == 0)
        {
            throw new InvalidOperationException(
                "JWT issuer validation is enabled, but no Issuer or ValidIssuers were configured.");
        }

        if (jwt.ValidateAudience &&
            string.IsNullOrWhiteSpace(jwt.Audience) && jwt.ValidAudiences.Count == 0)
        {
            throw new InvalidOperationException(
                "JWT audience validation is enabled, but no Audience or ValidAudiences were configured.");
        }
    }

    private static string? NullIfWhiteSpace(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}

/// <summary>
/// Compatibility alias for the original public type name.
/// </summary>
[Obsolete("Use BonAspNetCoreAuthenticationJwtModule instead.")]
public sealed class BonAspnetCoreAuthenticationJwtModule : BonAspNetCoreAuthenticationJwtModule
{
}
