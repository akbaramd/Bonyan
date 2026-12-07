using System.Reflection;
using BlazorBootstrap;
using Bonyan.Module.IdentityManagement.Blazimum.Components;
using Bonyan.Ui.Blazimum.Shell;

namespace Bonyan.Module.IdentityManagement.Blazimum;

public sealed class IdentityManagementBlazimumModule : IBlazimumUiModule
{
    public string Name => "Identity & access";

    public int Order => 100;

    public Assembly PageAssembly => typeof(IdentityManagementBlazimumModule).Assembly;

    public IEnumerable<NavItem> GetNavigationItems()
    {
        yield return new NavItem
        {
            Id = "identity-overview",
            Href = "identity",
            IconName = IconName.PeopleFill,
            Text = "Identity"
        };
    }

    public IEnumerable<BlazimumUiContribution> GetContributions()
    {
        yield return new BlazimumUiContribution(
            BlazimumUiSlots.AppBarEnd,
            typeof(IdentityAccountMenu),
            Order: 900);
        yield return new BlazimumUiContribution(
            BlazimumUiSlots.DashboardHeader,
            typeof(IdentityDashboardHeader),
            Order: 100);
        yield return new BlazimumUiContribution(
            BlazimumUiSlots.DashboardMetrics,
            typeof(IdentitySessionMetric),
            Order: 50);
        yield return new BlazimumUiContribution(
            BlazimumUiSlots.DashboardAside,
            typeof(IdentitySecurityWidget),
            Order: 100);
    }
}
