using System.Reflection;
using Bonyan.Ui.Blazimum.Navigation;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.Ui.Blazimum;

internal static class BlazimumContributorDiscovery
{
    public static IReadOnlyList<IBlazimumMenuContributor> CreateContributors(IServiceProvider serviceProvider)
    {
        LoadReferencedBonyanAssemblies();

        var contributors = serviceProvider.GetServices<IBlazimumMenuContributor>().ToList();
        contributors.Add(new BlazimumCoreMenuContributor());

        var knownTypes = contributors.Select(x => x.GetType()).ToHashSet();
        foreach (var type in AppDomain.CurrentDomain.GetAssemblies()
                     .Where(x => !x.IsDynamic)
                     .SelectMany(GetLoadableTypes)
                     .Where(IsContributorType))
        {
            if (!knownTypes.Add(type))
            {
                continue;
            }

            if (ActivatorUtilities.CreateInstance(serviceProvider, type) is IBlazimumMenuContributor contributor)
            {
                contributors.Add(contributor);
            }
        }

        return contributors.OrderBy(x => x.Priority).ToList();
    }

    private static void LoadReferencedBonyanAssemblies()
    {
        var entryAssembly = Assembly.GetEntryAssembly();
        if (entryAssembly is null)
        {
            return;
        }

        var loadedNames = AppDomain.CurrentDomain.GetAssemblies()
            .Where(x => !x.IsDynamic)
            .Select(x => x.GetName().FullName)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var pending = new Queue<AssemblyName>(
            entryAssembly.GetReferencedAssemblies()
                .Where(IsBonyanAssembly));

        while (pending.Count > 0)
        {
            var assemblyName = pending.Dequeue();
            if (loadedNames.Contains(assemblyName.FullName))
            {
                continue;
            }

            try
            {
                var assembly = Assembly.Load(assemblyName);
                loadedNames.Add(assembly.GetName().FullName);

                foreach (var reference in assembly.GetReferencedAssemblies().Where(IsBonyanAssembly))
                {
                    if (!loadedNames.Contains(reference.FullName))
                    {
                        pending.Enqueue(reference);
                    }
                }
            }
            catch
            {
                // Optional modules may be unavailable in a particular host.
            }
        }
    }

    private static bool IsBonyanAssembly(AssemblyName assemblyName) =>
        assemblyName.Name?.StartsWith("Bonyan.", StringComparison.OrdinalIgnoreCase) == true;

    private static bool IsContributorType(Type type) =>
        typeof(IBlazimumMenuContributor).IsAssignableFrom(type) &&
        type is { IsAbstract: false, IsInterface: false } &&
        type != typeof(BlazimumCoreMenuContributor);

    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.OfType<Type>();
        }
        catch
        {
            return Array.Empty<Type>();
        }
    }
}
