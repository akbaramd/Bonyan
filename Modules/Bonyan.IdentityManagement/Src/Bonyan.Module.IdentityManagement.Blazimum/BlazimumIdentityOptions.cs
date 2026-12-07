namespace Bonyan.Module.IdentityManagement.Blazimum;

public sealed class BlazimumIdentityOptions
{
    public string ExternalLoginUrl { get; set; } = string.Empty;

    public string LoginPath { get; set; } = "account/login";

    public string DefaultAuthenticatedPath { get; set; } = string.Empty;
}
