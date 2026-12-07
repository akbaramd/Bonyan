namespace Bonyan.Modularity.Abstractions;

/// <summary>
/// Stops entered module lifecycles in reverse dependency order.
/// Implementations must not execute a module's shutdown hook more than once.
/// </summary>
public interface IBonModuleShutdown
{
    Task ShutdownModulesAsync(CancellationToken cancellationToken = default);
}
