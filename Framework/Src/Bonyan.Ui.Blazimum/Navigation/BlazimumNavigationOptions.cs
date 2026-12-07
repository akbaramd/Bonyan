using Bonyan.Ui.Blazimum.Navigation;

namespace Bonyan.Ui.Blazimum;

public sealed class BlazimumNavigationOptions
{
    public string ProductName { get; set; } = "Bonyan Admin";
    public string OrganizationName { get; set; } = "Organization workspace";
    public string ProductInitials { get; set; } = "BA";
    public string HomeUrl { get; set; } = "/admin";
    public string UserDisplayName { get; set; } = "Administrator";
    public Func<BlazimumMenuConfigurationContext, ValueTask>? ConfigureMenu { get; set; }
}
