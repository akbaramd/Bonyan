using Bonyan.Modularity.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bonyan.Modularity;

/// <summary>
/// Creates one module instance for discovery, lifecycle execution and service resolution.
/// Module construction precedes runtime container creation.
/// </summary>
public sealed class DiModuleActivator : IModuleActivator
{
    private readonly ILogger<DiModuleActivator>? _logger;
    private readonly ModuleOwnership? _ownership;

    public DiModuleActivator(ILogger<DiModuleActivator>? logger = null)
    {
        _logger = logger;
    }

    internal DiModuleActivator(ModuleOwnership ownership, ILogger<DiModuleActivator>? logger = null)
        : this(logger)
    {
        _ownership = ownership;
    }

    public IBonModule CreateAndRegister(IServiceCollection services, Type moduleType)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(moduleType);
        if (!BonModule.IsBonyanModule(moduleType))
            throw new InvalidOperationException($"{moduleType.FullName} must be a concrete Bonyan module.");

        try
        {
            var registrations = services.Where(d => d.ServiceType == moduleType && !d.IsKeyedService).ToArray();
            if (registrations.LastOrDefault()?.ImplementationInstance is IBonModule registered)
                return registered;

            // The final container does not exist during discovery. Only explicitly
            // supplied instances are safe constructor dependencies at this stage.
            var instance = (IBonModule)ActivatorUtilities.CreateInstance(
                new BootstrapServices(services), moduleType);

            _ownership?.Track(instance);

            foreach (var registration in registrations)
                services.Remove(registration);
            services.AddSingleton(moduleType, instance);
            return instance;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to activate module {ModuleType}", moduleType.FullName);
            throw new InvalidOperationException(
                $"Cannot activate module {moduleType.FullName}. Constructor dependencies must be pre-registered instances; resolve runtime services from lifecycle contexts.", ex);
        }
    }

    private sealed class BootstrapServices(IServiceCollection services) : IServiceProvider, IServiceProviderIsService
    {
        public object? GetService(Type serviceType)
            => serviceType == typeof(IServiceProviderIsService)
                ? this
                : services.LastOrDefault(d => !d.IsKeyedService && d.ServiceType == serviceType)?.ImplementationInstance;

        public bool IsService(Type serviceType) => GetService(serviceType) != null;
    }
}
