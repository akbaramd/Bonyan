using JetBrains.Annotations;

namespace Bonyan.Plugins;

public class TypePlugInSource : IPlugInSource
{
    private readonly Type[] _moduleTypes;

    public TypePlugInSource(params Type[]? moduleTypes)
    {
        _moduleTypes = moduleTypes?.Distinct().ToArray() ?? [];
    }

    [NotNull]
    public Type[] GetModules()
    {
        return (Type[])_moduleTypes.Clone();
    }
}
