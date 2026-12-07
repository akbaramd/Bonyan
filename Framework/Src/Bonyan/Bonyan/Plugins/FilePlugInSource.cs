using System.Runtime.Loader;
using Bonyan.Exceptions;
using Bonyan.Modularity.Abstractions;

namespace Bonyan.Plugins;

/// <summary>
/// Discovers modules in explicitly selected managed assemblies.
/// Invalid files fail discovery rather than silently dropping modules.
/// </summary>
public class FilePlugInSource : IPlugInSource
{
    private readonly string[] _filePaths;
    public string[] FilePaths => (string[])_filePaths.Clone();

    public FilePlugInSource(params string[]? filePaths)
    {
        _filePaths = filePaths?.ToArray() ?? [];
    }

    public Type[] GetModules()
    {
        var modules = new HashSet<Type>();
        foreach (var filePath in _filePaths)
        {
            try
            {
                var absolutePath = Path.GetFullPath(filePath);
                var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(absolutePath);
                foreach (var type in assembly.GetTypes().Where(BonModule.IsBonyanModule))
                    modules.Add(type);
            }
            catch (Exception failure)
            {
                throw new BonException($"Could not discover modules in plugin assembly '{filePath}'.", failure);
            }
        }

        return modules.ToArray();
    }
}
