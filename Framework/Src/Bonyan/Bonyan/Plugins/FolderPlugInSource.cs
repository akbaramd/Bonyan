using System.Reflection;
using Bonyan.Exceptions;

namespace Bonyan.Plugins;

/// <summary>
/// Discovers modules from manifests and managed DLLs in a plugin directory.
/// Directory scanning ignores non-managed DLLs, but explicit manifests are strict.
/// </summary>
public class FolderPlugInSource : IPlugInSource
{
    private IReadOnlyList<PluginManifest> _discoveredManifests = [];

    public string Folder { get; }
    public SearchOption SearchOption { get; set; }
    public Func<string, bool>? Filter { get; set; }
    public bool AutoDiscoverJsonManifests { get; set; } = true;
    public IReadOnlyList<PluginManifest> DiscoveredManifests => _discoveredManifests;

    public FolderPlugInSource(string folder, SearchOption searchOption = SearchOption.TopDirectoryOnly)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        Folder = folder;
        SearchOption = searchOption;
    }

    public Type[] GetModules()
    {
        var folder = Path.GetFullPath(Folder);
        _discoveredManifests = [];
        var modules = new HashSet<Type>();
        try
        {
            IReadOnlyList<PluginManifest> manifests = [];
            if (AutoDiscoverJsonManifests)
            {
                var source = new JsonPluginSource(Directory.EnumerateFiles(folder, "plugin.json", SearchOption)
                    .Where(path => Filter?.Invoke(path) ?? true)
                    .OrderBy(path => path, StringComparer.Ordinal)
                    .ToArray());
                modules.UnionWith(source.GetModules());
                manifests = source.Manifests;
            }

            var managedFiles = Directory.EnumerateFiles(folder, "*", SearchOption)
                .Where(path => string.Equals(Path.GetExtension(path), ".dll", StringComparison.OrdinalIgnoreCase))
                .Where(path => Filter?.Invoke(path) ?? true)
                .OrderBy(path => path, StringComparer.Ordinal)
                .Where(IsManagedAssembly)
                .ToArray();
            modules.UnionWith(new FilePlugInSource(managedFiles).GetModules());
            _discoveredManifests = manifests;
            return modules.ToArray();
        }
        catch (Exception failure)
        {
            throw new BonException($"Could not discover plugins in '{folder}'.", failure);
        }
    }

    private static bool IsManagedAssembly(string path)
    {
        try
        {
            _ = AssemblyName.GetAssemblyName(path);
            return true;
        }
        catch (BadImageFormatException)
        {
            // Native dependencies are often shipped alongside managed plugins.
            return false;
        }
    }
}
