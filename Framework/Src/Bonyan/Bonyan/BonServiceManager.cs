using System.Collections.Concurrent;

namespace Bonyan;

public class BonServiceManager
{
    public string ServiceId { get; set; } = string.Empty;

    private readonly ConcurrentDictionary<string, Func<BonHealthStatus>> _moduleHealth = new(StringComparer.Ordinal);

    /// <summary>
    /// Registers a module's health information.
    /// </summary>
    /// <param name="moduleName">The name of the module.</param>
    /// <param name="statusProvider">A function that provides the current health status of the module.</param>
    public void RegisterFeatureHealth(string moduleName, Func<BonHealthStatus> statusProvider)
    {
        if (string.IsNullOrWhiteSpace(moduleName))
            throw new ArgumentException("Module name cannot be null or empty.", nameof(moduleName));

        if (statusProvider == null)
            throw new ArgumentNullException(nameof(statusProvider));

        _moduleHealth[moduleName] = statusProvider;
    }

    /// <summary>
    /// Gets the health status of all registered modules.
    /// </summary>
    /// <returns>A dictionary of module names and their health statuses.</returns>
    public IReadOnlyDictionary<string, BonHealthStatus> GetFeatureHealthStatuses()
    {
        var statuses = new Dictionary<string, BonHealthStatus>();

        foreach (var (moduleName, statusProvider) in _moduleHealth.ToArray())
        {
            statuses[moduleName] = statusProvider();
        }

        return statuses;
    }

}

public enum BonHealthStatus
{
    Up,
    Down,
    Degraded
}
