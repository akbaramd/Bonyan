using Bonyan.Modularity.Abstractions;
using Microsoft.Extensions.Hosting;

namespace Bonyan.Modularity;

/// <summary>
/// Runs module shutdown after hosted services have finished stopping, while
/// the application's service provider is still available.
/// </summary>
internal sealed class ModuleShutdownHostedService(IBonModuleShutdown shutdown) : IHostedLifecycleService
{
    public Task StartingAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StoppedAsync(CancellationToken cancellationToken) => shutdown.ShutdownModulesAsync(cancellationToken);
}
