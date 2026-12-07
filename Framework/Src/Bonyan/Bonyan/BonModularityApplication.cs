using System.Linq;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Bonyan.Plugins;
using Bonyan.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Bonyan;

/// <summary>
/// Manages the modular application lifecycle, including module loading, configuration, and initialization.
/// </summary>
/// <typeparam name="TModule">The type of the root module.</typeparam>
public class BonModularityApplication<TModule> : IBonModularityApplication, IBonModuleShutdown, IAsyncDisposable where TModule : IBonModule
{
    private readonly IServiceCollection _serviceCollection;
    private readonly string _serviceKey;
    private readonly string _serviceTitle;
    private readonly IBonModuleLoader _moduleLoader;
    private readonly IAssemblyFinder _assemblyFinder;
    private readonly ITypeFinder _typeFinder;
    private readonly PlugInSourceList _plugInSources;
    private readonly bool _deferServiceProviderCreation;
    private bool _configured;
    private readonly ModuleOwnership _moduleOwnership = new();
    private int _disposed;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly List<BonModuleDescriptor> _enteredModules = [];
    private LifecycleState _lifecycleState = LifecycleState.Configured;

    private enum LifecycleState
    {
        Configured,
        Initializing,
        Initialized,
        Stopped,
        Faulted
    }

    /// <summary>
    /// Gets the service provider for dependency resolution.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown if accessed before configuration completes.</exception>
    public IServiceProvider ServiceProvider
    {
        get
        {
            if (_serviceProvider == null)
                throw new InvalidOperationException(
                    "ServiceProvider is not available. Ensure the application host has created and attached its service provider.");
            return _serviceProvider;
        }

    }

    private IServiceProvider? _serviceProvider;

    /// <summary>
    /// Gets all loaded modules.
    /// </summary>
    public IReadOnlyList<BonModuleDescriptor> Modules { get; private set; } = Array.Empty<BonModuleDescriptor>();

    /// <summary>
    /// Gets the plugin sources used by the application.
    /// </summary>
    public PlugInSourceList PlugInSources => _plugInSources;

    /// <summary>
    /// Initializes a new instance of <see cref="BonModularityApplication{TModule}"/>.
    /// </summary>
    /// <param name="serviceCollection">The service collection for dependency registration.</param>
    /// <param name="serviceKey">The service key (unique identifier). Required.</param>
    /// <param name="serviceTitle">The service title (display name). Required.</param>
    /// <param name="creationContext">Optional configuration during application creation.</param>
    public BonModularityApplication(
        IServiceCollection serviceCollection,
        string serviceKey,
        string serviceTitle,
        Action<BonConfigurationContext>? creationContext = null)
        : this(serviceCollection, serviceKey, serviceTitle, creationContext, deferServiceProviderCreation: false)
    {
    }

    protected BonModularityApplication(
        IServiceCollection serviceCollection,
        string serviceKey,
        string serviceTitle,
        Action<BonConfigurationContext>? creationContext,
        bool deferServiceProviderCreation)
    {
        _serviceCollection = serviceCollection ?? throw new ArgumentNullException(nameof(serviceCollection));
        
        // Service key is required - validate it
        if (string.IsNullOrWhiteSpace(serviceKey))
        {
            throw new ArgumentException("Service key is required and cannot be null, empty, or whitespace.", nameof(serviceKey));
        }
        
        // Service title is required - validate it
        if (string.IsNullOrWhiteSpace(serviceTitle))
        {
            throw new ArgumentException("Service title is required and cannot be null, empty, or whitespace.", nameof(serviceTitle));
        }
        
        _serviceKey = serviceKey;
        _serviceTitle = serviceTitle;
        _deferServiceProviderCreation = deferServiceProviderCreation;

        // Do not build a temporary service provider to obtain startup loggers.
        // Loggers created by a temporary provider keep references to its providers
        // (including Windows EventLog) and become invalid as soon as it is disposed.
        // The modularity bootstrap components accept null loggers and are later
        // registered in the final application provider.
        var catalog = new ModuleCatalog();
        var metadataProvider = new AttributeModuleMetadataProvider();
        var graphBuilder = new DependencyGraphBuilder();
        var activator = new DiModuleActivator(_moduleOwnership);

        _moduleLoader = new BonModuleLoader(catalog, metadataProvider, graphBuilder, activator);
        
        _assemblyFinder = new AssemblyFinder(this);
        _typeFinder = new TypeFinder(_assemblyFinder);
        _plugInSources = new PlugInSourceList();

        // Module configuration can need the discovered assemblies (for example,
        // conventional MVC controller discovery), so expose these objects before
        // the configuration phases start.
        var originalRegistrations = _serviceCollection.ToArray();
        try
        {
            _serviceCollection.AddObjectAccessor<IAssemblyFinder>(_assemblyFinder);
            _serviceCollection.AddObjectAccessor(_plugInSources);
            ConfigureModulesAsync(creationContext).GetAwaiter().GetResult();
        }
        catch (Exception failure)
        {
            try { _moduleOwnership.Dispose(); }
            catch (Exception cleanup) { failure.Data["Bonyan.ModuleDisposalError"] = cleanup; }

            // Restore registrations, not arbitrary external effects of user hooks.
            _serviceCollection.Clear();
            foreach (var registration in originalRegistrations)
                _serviceCollection.Add(registration);
            throw;
        }
    }

    /// <summary>
    /// Configures all modules in the application.
    /// </summary>
    public Task ConfigureModulesAsync(Action<BonConfigurationContext>? action = null)
    {
        if (_configured)
            throw new InvalidOperationException("The modular application has already been configured.");
        _configured = true;

        _serviceCollection.AddBonyan(_serviceKey, context =>
        {
            // The creation callback is invoked once, before discovery, so plugin and
            // service registration share the same bootstrap context.
            action?.Invoke(context);
            _plugInSources.AddRange(context.PlugInSources);
            Modules = Array.AsReadOnly(_moduleLoader.LoadModules(_serviceCollection, typeof(TModule), _serviceKey, _serviceTitle, _plugInSources));
            _moduleOwnership.SetDependencyOrder(Modules);
            RegisterCoreServices();
            InitializeModuleServices();

            // Create separate contexts for each configuration phase
            // This ensures proper access control: PreConfigure only in PreConfigure phase, etc.
            using var preContext = new BonPreConfigurationContext(_serviceCollection)
            {
                ServiceManager = context.ServiceManager
            };
            preContext.PlugInSources.AddRange(context.PlugInSources);

            // Phase 1: PreConfigure - only PreConfigure operations available
            ExecuteModulePhases("PreConfigure", preContext, async (module, ctx) =>
            {
                var configModule = module as IConfigurableModule;
                if (configModule != null)
                {
                    await configModule.OnPreConfigureAsync(ctx, default);
                }
            }).GetAwaiter().GetResult();
            
            using var configureContext = new BonConfigurationContext(_serviceCollection)
            {
                ServiceManager = context.ServiceManager
            };
            configureContext.PlugInSources.AddRange(context.PlugInSources);
            // Phase 2: Configure - only Configure operations available
            ExecuteModulePhases("Configure", configureContext, async (module, ctx) =>
            {
                var configModule = module as IConfigurableModule;
                if (configModule != null)
                {
                    await configModule.OnConfigureAsync(ctx, default);
                }
            }).GetAwaiter().GetResult();
            
            using var postContext = new BonPostConfigurationContext(_serviceCollection)
            {
                ServiceManager = context.ServiceManager
            };
            postContext.PlugInSources.AddRange(context.PlugInSources);
            // Phase 3: PostConfigure - only PostConfigure operations available
            ExecuteModulePhases("PostConfigure", postContext, async (module, ctx) =>
            {
                var configModule = module as IConfigurableModule;
                if (configModule != null)
                {
                    await configModule.OnPostConfigureAsync(ctx, default);
                }
            }).GetAwaiter().GetResult();
        });

        _serviceCollection.AddAssembly(typeof(IBonModularityApplication));
        _serviceCollection.AddSingleton<ModuleOwnership>(_ => _moduleOwnership);

        // A standalone application owns its provider. A hosted application must use
        // the host's provider and never create a second root container.
        _serviceCollection.TryAddObjectAccessor<IServiceProvider>();
        if (!_deferServiceProviderCreation)
        {
            var provider = _serviceCollection.BuildServiceProvider(validateScopes: true);
            try
            {
                AttachServiceProvider(provider);
            }
            catch (Exception failure)
            {
                try { provider.Dispose(); }
                catch (Exception cleanup) { failure.Data["Bonyan.ProviderDisposalError"] = cleanup; }
                throw;
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Initializes all modules in the application.
    /// </summary>
    /// <param name="serviceProvider">The service provider to use during initialization.</param>
    public Task InitializeModulesAsync(IServiceProvider serviceProvider)
    {
        return InitializeModulesAsync(serviceProvider, CancellationToken.None);
    }

    /// <summary>
    /// Initializes all modules in the application with cancellation support.
    /// </summary>
    /// <param name="serviceProvider">The service provider to use during initialization.</param>
    /// <param name="cancellationToken">Cancellation token for async operations.</param>
    public async Task InitializeModulesAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            cancellationToken.ThrowIfCancellationRequested();
            if (_serviceProvider is not null && !ReferenceEquals(_serviceProvider, serviceProvider))
                throw new InvalidOperationException("A different service provider has already been attached.");

            if (_lifecycleState == LifecycleState.Initialized)
                return;
            if (_lifecycleState != LifecycleState.Configured)
                throw new InvalidOperationException($"Cannot initialize modules in state '{_lifecycleState}'.");

            _lifecycleState = LifecycleState.Initializing;
            try
            {
                AttachServiceProvider(serviceProvider);
                using var context = new BonInitializedContext(serviceProvider);

                foreach (var module in Modules)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    // A hook can allocate resources before throwing. Include it in rollback
                    // as soon as the first initialization phase is entered.
                    _enteredModules.Add(module);
                    await InvokePhaseAsync(module, "PreInitialize",
                        instance => instance.OnPreInitializeAsync(context, cancellationToken)).ConfigureAwait(false);
                }

                foreach (var module in _enteredModules)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await InvokePhaseAsync(module, "Initialize",
                        instance => instance.OnInitializeAsync(context, cancellationToken)).ConfigureAwait(false);
                }

                foreach (var module in _enteredModules)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await InvokePhaseAsync(module, "PostInitialize",
                        instance => instance.OnPostInitializeAsync(context, cancellationToken)).ConfigureAwait(false);
                }

                cancellationToken.ThrowIfCancellationRequested();
                _lifecycleState = LifecycleState.Initialized;
            }
            catch (Exception failure)
            {
                _lifecycleState = LifecycleState.Faulted;
                // Cancellation of startup must not cancel the compensating cleanup.
                try
                {
                    var cleanupFailures = await ShutdownEnteredModulesAsync(CancellationToken.None).ConfigureAwait(false);
                    if (cleanupFailures.Count != 0)
                        failure.Data["Bonyan.ModuleShutdownErrors"] = new AggregateException(cleanupFailures);
                }
                catch (Exception cleanup)
                {
                    failure.Data["Bonyan.ModuleShutdownErrors"] = cleanup;
                }
                throw;
            }
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    /// <summary>
    /// Runs shutdown hooks once, in reverse dependency order. A failure in one
    /// module does not prevent other entered modules from being stopped.
    /// </summary>
    /// <remarks>
    /// Concurrent lifecycle calls are serialized. Module hooks must not call
    /// initialization or shutdown recursively on this application.
    /// </remarks>
    public async Task ShutdownModulesAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_lifecycleState != LifecycleState.Initialized)
                return;

            _lifecycleState = LifecycleState.Stopped;
            var failures = await ShutdownEnteredModulesAsync(cancellationToken).ConfigureAwait(false);
            if (failures.Count == 1)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failures[0]).Throw();
            if (failures.Count > 1)
                throw new AggregateException("One or more modules failed during shutdown.", failures);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private async Task<List<Exception>> ShutdownEnteredModulesAsync(CancellationToken cancellationToken)
    {
        var failures = new List<Exception>();
        if (_enteredModules.Count == 0)
            return failures;

        using var context = new BonShutdownContext(ServiceProvider);
        for (var index = _enteredModules.Count - 1; index >= 0; index--)
        {
            try
            {
                await InvokePhaseAsync(_enteredModules[index], "Shutdown",
                    instance => instance.OnShutdownAsync(context, cancellationToken)).ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                failures.Add(failure);
            }
        }

        _enteredModules.Clear();
        return failures;
    }

    private static async ValueTask InvokePhaseAsync(
        BonModuleDescriptor module, string phaseName, Func<IBonModule, ValueTask> action)
    {
        try
        {
            var instance = module.Instance
                ?? throw new InvalidOperationException($"Module {module.ModuleType.FullName} has no instance.");
            await action(instance).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception failure)
        {
            throw new ModulePhaseException(phaseName, module.ModuleType, failure);
        }
    }

    /// <summary>
    /// Executes a specific lifecycle phase for each module (legacy sync version for backward compatibility).
    /// </summary>
    /// <typeparam name="TContext">The context type passed to the module phase.</typeparam>
    /// <param name="context">The lifecycle context for the phase.</param>
    /// <param name="phaseAction">The action to execute for each module during the phase.</param>
    private async Task ExecuteModulePhases<TContext>(
        string phaseName,
        TContext context,
        Func<IBonModule, TContext, Task> phaseAction) where TContext : class
    {
        foreach (var module in Modules)
        {
            if (module.Instance == null) throw new InvalidOperationException($"Module {module.ModuleType.FullName} has no instance.");

            try
            {
                await phaseAction(module.Instance, context);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new ModulePhaseException(phaseName, module.ModuleType, ex);
            }
        }
    }

    /// <summary>
    /// Registers core services required by the modular application.
    /// Then runs all conventional registrars (added by modules in OnConfigureAsync) for each assembly.
    /// </summary>
    private void RegisterCoreServices()
    {
        // Register object accessors
        _serviceCollection.AddObjectAccessor(_moduleLoader);
        // Register core services (removed duplicates - fixes issue #16)
        _serviceCollection.TryAddSingleton(_moduleLoader);
        _serviceCollection.TryAddSingleton<IModuleContainer>(this);
        _serviceCollection.TryAddSingleton<IBonModuleContainer>(this);
        _serviceCollection.TryAddSingleton<IBonModuleConfigurator>(this);
        _serviceCollection.TryAddSingleton<IBonModuleInitializer>(this);
        _serviceCollection.TryAddSingleton<IBonModuleShutdown>(this);
        if (_deferServiceProviderCreation)
            _serviceCollection.TryAddEnumerable(
                ServiceDescriptor.Singleton<IHostedService, ModuleShutdownHostedService>());
        _serviceCollection.TryAddSingleton<IBonModularityApplication>(this);
        _serviceCollection.TryAddSingleton<IAssemblyFinder>(_assemblyFinder);
        _serviceCollection.TryAddSingleton<ITypeFinder>(_typeFinder);
        _serviceCollection.TryAddSingleton(_plugInSources);

    }

    /// <summary>
    /// Initializes module services with the current service collection.
    /// Also initializes enhanced module properties if the module inherits from BonModuleEnhanced.
    /// </summary>
    private void InitializeModuleServices()
    {
        foreach (var module in Modules)
        {
            if (module.Instance != null)
            {
                module.Instance.Services = _serviceCollection;
                
                // Initialize enhanced module properties if applicable
                if (module.Instance is BonModuleEnhanced enhancedModule)
                {
                    using var context = new BonConfigurationContext(_serviceCollection);
                    enhancedModule.InitializeModuleProperties(context);
                }
            }
        }
    }

    /// <summary>
    /// Stops initialized modules and releases bootstrap-owned resources.
    /// For hosted applications, the host remains responsible for its provider.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        var failures = new List<Exception>();
        try { await ShutdownModulesAsync().ConfigureAwait(false); }
        catch (Exception failure) { failures.Add(failure); }

        if (!_deferServiceProviderCreation)
        {
            try
            {
                if (_serviceProvider is IAsyncDisposable asyncProvider)
                    await asyncProvider.DisposeAsync().ConfigureAwait(false);
                else if (_serviceProvider is IDisposable provider)
                    provider.Dispose();
            }
            catch (Exception failure) { failures.Add(failure); }
        }

        try { _moduleOwnership.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }

        if (failures.Count != 0)
            throw new AggregateException("Modular application disposal failed.", failures);
    }

    private void AttachServiceProvider(IServiceProvider provider)
    {
        if (_serviceProvider is not null)
        {
            if (!ReferenceEquals(_serviceProvider, provider))
                throw new InvalidOperationException("A different service provider has already been attached.");
            return;
        }

        _serviceProvider = provider;
        // Eagerly resolve the owner so both Microsoft DI and Autofac track disposal.
        provider.GetRequiredService<ModuleOwnership>();
        _serviceCollection.TryAddObjectAccessor<IServiceProvider>().Value = provider;
        foreach (var enhanced in Modules.Select(m => m.Instance).OfType<BonModuleEnhanced>())
            enhanced.InitializeRuntimeProperties(provider);
    }
}
