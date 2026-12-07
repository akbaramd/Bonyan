using System.Text.Json;
using Bonyan.Exceptions;

namespace Bonyan.Plugins;

/// <summary>
/// Discovers modules declared by explicit plugin manifests.
/// All declared files must exist; discovery errors are reported with manifest context.
/// </summary>
/// <remarks>
/// Plugins execute in the application's default load context and must be trusted.
/// Manifest path checks are not a security sandbox.
/// </remarks>
public class JsonPluginSource : IPlugInSource
{
    private readonly List<PluginManifest> _manifests = [];

    public IReadOnlyList<PluginManifest> Manifests =>
        Array.AsReadOnly(_manifests.Select(CopyManifest).ToArray());

    public JsonPluginSource(params string[] jsonFilePaths)
    {
        foreach (var path in jsonFilePaths ?? [])
        {
            try
            {
                var fullPath = Path.GetFullPath(path);
                var manifest = JsonSerializer.Deserialize<PluginManifest>(File.ReadAllText(fullPath))
                    ?? throw new InvalidDataException("A plugin manifest must contain an object.");
                manifest.DirectoryPath = Path.GetDirectoryName(fullPath)!;
                ArgumentException.ThrowIfNullOrWhiteSpace(manifest.Name);
                ArgumentException.ThrowIfNullOrWhiteSpace(manifest.EntryPoint);
                if (manifest.AdditionalFiles is null)
                    throw new InvalidDataException("additionalFiles must be an array.");

                // Validate every path before loading any assembly.
                GetAssemblyPaths(manifest);
                _manifests.Add(manifest);
            }
            catch (Exception failure)
            {
                throw new BonException($"Invalid plugin manifest '{path}'.", failure);
            }
        }
    }

    public Type[] GetModules()
    {
        var modules = new HashSet<Type>();
        foreach (var manifest in _manifests)
        {
            try
            {
                modules.UnionWith(new FilePlugInSource(GetAssemblyPaths(manifest)).GetModules());
            }
            catch (Exception failure)
            {
                throw new BonException($"Could not load plugin '{manifest.Name}' from '{manifest.DirectoryPath}'.", failure);
            }
        }

        return modules.ToArray();
    }

    private static string[] GetAssemblyPaths(PluginManifest manifest)
        => new[] { manifest.EntryPoint }.Concat(manifest.AdditionalFiles)
            .Select(path => ResolveAssemblyPath(manifest.DirectoryPath, path))
            .Distinct(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
            .ToArray();

    private static string ResolveAssemblyPath(string directory, string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        if (Path.IsPathRooted(relativePath))
            throw new InvalidDataException($"Plugin assembly path '{relativePath}' must be relative.");

        var fullPath = Path.GetFullPath(relativePath, directory);
        var relative = Path.GetRelativePath(directory, fullPath);
        if (Path.IsPathRooted(relative) || relative == ".." ||
            relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException($"Plugin assembly path '{relativePath}' leaves its manifest directory.");

        if (!string.Equals(Path.GetExtension(fullPath), ".dll", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Plugin assembly path '{relativePath}' is not a DLL.");

        if (!File.Exists(fullPath))
            throw new FileNotFoundException("Declared plugin assembly is missing.", fullPath);

        return fullPath;
    }

    private static PluginManifest CopyManifest(PluginManifest manifest) => new()
    {
        Name = manifest.Name,
        Version = manifest.Version,
        Description = manifest.Description,
        Authors = manifest.Authors?.ToArray() ?? [],
        EntryPoint = manifest.EntryPoint,
        AdditionalFiles = manifest.AdditionalFiles.ToArray(),
        Tags = manifest.Tags?.ToArray() ?? [],
        DirectoryPath = manifest.DirectoryPath
    };
}
