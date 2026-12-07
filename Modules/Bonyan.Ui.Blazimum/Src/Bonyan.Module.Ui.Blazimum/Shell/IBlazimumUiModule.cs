using System.Reflection;
using BlazorBootstrap;

namespace Bonyan.Ui.Blazimum.Shell;

public interface IBlazimumUiModule
{
    string Name { get; }

    int Order { get; }

    Assembly PageAssembly { get; }

    IEnumerable<NavItem> GetNavigationItems();

    IEnumerable<BlazimumUiContribution> GetContributions() =>
        Array.Empty<BlazimumUiContribution>();
}
