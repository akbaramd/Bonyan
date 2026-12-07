namespace BlazimumTemplate.Backend.Authentication;

public sealed class DejbanOidcOptions
{
    public const string SectionName = "Authentication:Dejban";
    public const string Scheme = "Dejban";
    public const string ExternalCookieScheme = "Blazimum.External";

    public bool Enabled { get; set; } = true;
    public string Authority { get; set; } = "https://dejban.wa-nezam.org/";
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public bool RequireClientSecret { get; set; } = true;
    public bool RequireNonceValidation { get; set; } = true;
    public string CallbackPath { get; set; } = "/signin-dejban";
    public string BlazorBaseUrl { get; set; } = "https://localhost:7201";
    public string[] Scopes { get; set; } =
    {
        "openid",
        "profile",
        "email",
        "phone",
        "identity.national_id"
    };
}
