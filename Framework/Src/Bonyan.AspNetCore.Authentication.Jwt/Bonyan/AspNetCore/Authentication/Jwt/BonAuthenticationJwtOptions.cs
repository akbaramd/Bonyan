using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace Bonyan.AspNetCore.Authentication.Jwt;

public sealed class BonAuthenticationJwtOptions
{
    public bool Enabled { get; set; } = true;
    public string AuthenticationScheme { get; set; } = JwtBearerDefaults.AuthenticationScheme;
    public bool SetAsDefaultScheme { get; set; } = true;

    /// <summary>
    /// Authority used to discover signing keys and issuer metadata. Prefer this
    /// mode when tokens are issued by an OpenID Connect/OAuth authorization server.
    /// </summary>
    public string Authority { get; set; } = string.Empty;
    public string MetadataAddress { get; set; } = string.Empty;

    /// <summary>
    /// Symmetric signing secret for self-issued/internal tokens. It is mutually
    /// exclusive with Authority/MetadataAddress.
    /// </summary>
    public string SecretKey { get; set; } = string.Empty;

    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public ICollection<string> ValidIssuers { get; } = new List<string>();
    public ICollection<string> ValidAudiences { get; } = new List<string>();

    public bool ValidateIssuer { get; set; } = true;
    public bool ValidateAudience { get; set; } = true;
    public bool ValidateLifetime { get; set; } = true;
    public bool ValidateIssuerSigningKey { get; set; } = true;
    public bool RequireHttpsMetadata { get; set; } = true;
    public bool SaveToken { get; set; }
    public bool MapInboundClaims { get; set; }
    public string NameClaimType { get; set; } = "name";
    public string RoleClaimType { get; set; } = "role";
    public TimeSpan ClockSkew { get; set; } = TimeSpan.Zero;

    /// <summary>
    /// Applies advanced native token validation settings after Bonyan defaults.
    /// </summary>
    public Action<TokenValidationParameters>? ConfigureTokenValidationParameters { get; set; }

    /// <summary>
    /// Applies advanced native JWT bearer settings after Bonyan defaults.
    /// </summary>
    public Action<JwtBearerOptions>? ConfigureJwtBearer { get; set; }
}
