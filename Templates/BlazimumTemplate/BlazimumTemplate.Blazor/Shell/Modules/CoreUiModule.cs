using System.Reflection;
using BlazorBootstrap;
using BlazimumTemplate.Blazor.Shell.Components;
using Bonyan.Ui.Blazimum.Shell;

namespace BlazimumTemplate.Blazor.Shell.Modules;

public sealed class CoreUiModule : IBlazimumUiModule
{
    public string Name => "Core";

    public int Order => 0;

    public Assembly PageAssembly => typeof(CoreUiModule).Assembly;

    public IEnumerable<NavItem> GetNavigationItems()
    {
        yield return new NavItem
        {
            Id = "core-home",
            Href = string.Empty,
            IconName = IconName.HouseDoorFill,
            Text = "Home"
        };
    }

    public IEnumerable<BlazimumUiContribution> GetContributions()
    {
        yield return new BlazimumUiContribution(
            BlazimumUiSlots.DashboardMetrics,
            typeof(WorkspaceModuleMetric),
            Order: 0);
        yield return new BlazimumUiContribution(
            BlazimumUiSlots.DashboardSecondary,
            typeof(WorkspaceModulePortfolio),
            Order: 0);
    }
}
