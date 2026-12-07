using System.Reflection;
using BlazorBootstrap;
using Bonyan.Module.NotificationManagement.Blazimum.Components;
using Bonyan.Ui.Blazimum.Shell;

namespace Bonyan.Module.NotificationManagement.Blazimum;

public sealed class NotificationManagementBlazimumModule : IBlazimumUiModule
{
    public string Name => "Notifications";

    public int Order => 200;

    public Assembly PageAssembly => typeof(NotificationManagementBlazimumModule).Assembly;

    public IEnumerable<NavItem> GetNavigationItems()
    {
        yield return new NavItem
        {
            Id = "notifications",
            Href = "notifications",
            IconName = IconName.BellFill,
            Text = "Notifications"
        };
    }

    public IEnumerable<BlazimumUiContribution> GetContributions()
    {
        yield return new BlazimumUiContribution(
            BlazimumUiSlots.AppBarEnd,
            typeof(NotificationBell),
            Order: 100);
        yield return new BlazimumUiContribution(
            BlazimumUiSlots.DashboardMetrics,
            typeof(NotificationMetricWidget),
            Order: 100);
        yield return new BlazimumUiContribution(
            BlazimumUiSlots.DashboardPrimary,
            typeof(RecentNotificationsWidget),
            Order: 100);
    }
}
