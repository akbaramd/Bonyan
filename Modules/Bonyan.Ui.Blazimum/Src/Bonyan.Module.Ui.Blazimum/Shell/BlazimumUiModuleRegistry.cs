using System.Reflection;
using BlazorBootstrap;

namespace Bonyan.Ui.Blazimum.Shell;

public sealed class BlazimumUiModuleRegistry(IEnumerable<IBlazimumUiModule> modules)
{
    public IReadOnlyList<IBlazimumUiModule> Modules { get; } = modules
        .OrderBy(module => module.Order)
        .ThenBy(module => module.Name, StringComparer.Ordinal)
        .ToArray();

    public IReadOnlyList<NavItem> NavigationItems => Modules
        .SelectMany(module => module.GetNavigationItems())
        .ToArray();

    public IReadOnlyList<BlazimumUiContribution> GetContributions(string slot) => Modules
        .SelectMany(module => module.GetContributions())
        .Where(contribution => string.Equals(contribution.Slot, slot, StringComparison.Ordinal))
        .OrderBy(contribution => contribution.Order)
        .ThenBy(contribution => contribution.ComponentType.FullName, StringComparer.Ordinal)
        .ToArray();

    public IReadOnlyList<Assembly> GetAdditionalPageAssemblies(Assembly primaryAssembly) => Modules
        .Select(module => module.PageAssembly)
        .Where(assembly => assembly != primaryAssembly)
        .Distinct()
        .ToArray();
}
