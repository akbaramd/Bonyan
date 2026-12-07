using System.Linq;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Bonyan.Plugins;
using Bonyan.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bonyan;

/// <summary>
/// Manages the modular application lifecycle, including module loading, configuration, and initialization.
/// </summary>
/// <typeparam name="TModule">The type of the root module.</typeparam>
public class BonModularityApplication<TModule> : IBonModularityApplication where TModule : IBonModule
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
        private set => _serviceProvider = value;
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
        var activator = new DiModuleActivator();

        _moduleLoader = new BonModuleLoader(catalog, metadataProvider, graphBuilder, activator);
        
        _assemblyFinder = new AssemblyFinder(this);
        _typeFinder = new TypeFinder(_assemblyFinder);
        _plugInSources = new PlugInSourceList();

        // Module configuration can need the discovered assemblies (for example,
        // conventional MVC controller discovery), so expose these objects before
        // the configuration phases start.
        _serviceCollection.AddObjectAccessor<IAssemblyFinder>(_assemblyFinder);
        _serviceCollection.AddObjectAccessor(_plugInSources);

        ConfigureModulesAsync(creationContext).GetAwaiter().GetResult();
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
            Modules = _moduleLoader.LoadModules(_serviceCollection, typeof(TModule),
                _serviceKey, _serviceTitle, _plugInSources);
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

        // A standalone application owns its provider. A hosted application must use
        // the host's provider and never create a second root container.
        _serviceCollection.TryAddObjectAccessor<IServiceProvider>();
        if (!_deferServiceProviderCreation)
            AttachServiceProvider(_serviceCollection.BuildServiceProvider(validateScopes: true));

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
        cancellationToken.ThrowIfCancellationRequested();
        AttachServiceProvider(serviceProvider);

        // Create BonInitializedContext directly - it doesn't need to be registered as a service
        var context = new BonInitializedContext(serviceProvider);
        
        // Truly async execution (fixes deadlock risk)
        await ExecuteModulePhasesAsync("PreInitialize", context, (module, ctx, ct) =>
        {
            var initModule = module as IInitializableModule;
            return initModule != null 
                ? initModule.OnPreInitializeAsync(ctx, ct) 
                : ValueTask.CompletedTask;
        }, cancellationToken);
        
        await ExecuteModulePhasesAsync("Initialize", context, (module, ctx, ct) =>
        {
            var initModule = module as IInitializableModule;
            return initModule != null 
                ? initModule.OnInitializeAsync(ctx, ct) 
                : ValueTask.CompletedTask;
        }, cancellationToken);
        
        await ExecuteModulePhasesAsync("PostInitialize", context, (module, ctx, ct) =>
        {
            var initModule = module as IInitializableModule;
            return initModule != null 
                ? initModule.OnPostInitializeAsync(ctx, ct) 
                : ValueTask.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>
    /// Executes a specific lifecycle phase for each module (async version with cancellation support).
    /// </summary>
    /// <typeparam name="TContext">The context type passed to the module phase.</typeparam>
    /// <param name="context">The lifecycle context for the phase.</param>
    /// <param name="phaseAction">The action to execute for each module during the phase.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    private async Task ExecuteModulePhasesAsync<TContext>(
        string phaseName,
        TContext context,
        Func<IBonModule, TContext, CancellationToken, ValueTask> phaseAction,
        CancellationToken cancellationToken) where TContext : class
    {
        foreach (var module in Modules)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (module.Instance == null)
            {
                // Log warning instead of silent skip (fixes issue #5)
                // TODO: Add ILogger when available
                continue;
            }

            try
            {
                await phaseAction(module.Instance, context, cancellationToken);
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
            if (module.Instance == null) continue;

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

    private void AttachServiceProvider(IServiceProvider provider)
    {
        if (_serviceProvider != null && !ReferenceEquals(_serviceProvider, provider))
            throw new InvalidOperationException("A different service provider has already been attached.");
        _serviceProvider = provider;
        _serviceCollection.TryAddObjectAccessor<IServiceProvider>().Value = provider;
        foreach (var enhanced in Modules.Select(m => m.Instance).OfType<BonModuleEnhanced>())
            enhanced.InitializeRuntimeProperties(provider);
    }
}
