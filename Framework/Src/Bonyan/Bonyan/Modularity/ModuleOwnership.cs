using Bonyan.Modularity.Abstractions;

namespace Bonyan.Modularity;

/// <summary>
/// Owns only the module instances created during bootstrap. The runtime
/// provider tracks this owner, not the individual module registrations.
/// </summary>
internal sealed class ModuleOwnership : IDisposable
{
    private readonly List<IBonModule> _owned = [];
    private int _disposed;

    internal void Track(IBonModule module) => _owned.Add(module);

    internal void SetDependencyOrder(IReadOnlyList<BonModuleDescriptor> modules)
    {
        var owned = new HashSet<IBonModule>(_owned, ReferenceEqualityComparer.Instance);
        _owned.Clear();
        _owned.AddRange(modules.Select(m => m.Instance).OfType<IBonModule>().Where(owned.Contains));
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        var failures = new List<Exception>();
        for (var index = _owned.Count - 1; index >= 0; index--)
        {
            try { _owned[index].Dispose(); }
            catch (Exception failure) { failures.Add(failure); }
        }
        _owned.Clear();

        if (failures.Count != 0)
            throw new AggregateException("Module disposal failed.", failures);
    }
}
