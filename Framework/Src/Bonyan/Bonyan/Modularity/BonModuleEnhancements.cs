using System.Reflection;
using Bonyan.Modularity.Abstractions;
using Bonyan.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bonyan.Modularity;

/// <summary>
/// Enhanced base module class with common helper methods and properties.
/// Provides host-independent logging, configuration, and module metadata.
/// </summary>
public abstract class BonModuleEnhanced : BonModule
{
    /// <summary>
    /// Gets the logger for this module.
    /// </summary>
    protected ILogger? Logger { get; private set; }

    /// <summary>
    /// Gets the logger factory for creating loggers.
    /// </summary>
    protected ILoggerFactory? LoggerFactory { get; private set; }

    /// <summary>
    /// Gets the configuration instance.
    /// </summary>
    protected IConfiguration? Configuration { get; private set; }

    /// <summary>
    /// Gets information about this module.
    /// </summary>
    public ModuleInfo? ModuleInfo { get; protected set; }

    private IHostEnvironment? _hostEnvironment;
    private IBonModuleContainer? _moduleContainer;

    /// <summary>
    /// Initializes module properties from the configuration context.
    /// Called automatically during module configuration.
    /// </summary>
    internal void InitializeModuleProperties(BonConfigurationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Configuration uses the phase context; do not retain a logger from a disposed container.
        _hostEnvironment = context.GetService<IHostEnvironment>();
        Configuration = context.GetService<IConfiguration>();
        _moduleContainer = context.Services.GetSingletonInstanceOrNull<IBonModuleContainer>();
        LoggerFactory = context.Services.GetSingletonInstanceOrNull<ILoggerFactory>()
            ?? Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance;
        Logger = LoggerFactory.CreateLogger(GetType());

        // Initialize module info
        ModuleInfo = GetModuleInfo();
    }

    internal void InitializeRuntimeProperties(IServiceProvider provider)
    {
        _hostEnvironment = provider.GetService<IHostEnvironment>();
        Configuration = provider.GetService<IConfiguration>() ?? Configuration;
        LoggerFactory = provider.GetService<ILoggerFactory>()
            ?? Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance;
        Logger = LoggerFactory.CreateLogger(GetType());
    }

    /// <summary>
    /// Gets module metadata from attributes or module-specific overrides.
    /// </summary>
    protected virtual ModuleInfo GetModuleInfo()
    {
        var attr = GetType().GetCustomAttribute<ModuleInfoAttribute>();
        return new ModuleInfo
        {
            Name = attr?.Name ?? GetType().Name,
            Version = attr?.Version ?? "1.0.0",
            Description = attr?.Description,
            Author = attr?.Author,
            ModuleType = GetType()
        };
    }

    /// <summary>
    /// Creates a logger for a specific type.
    /// </summary>
    protected ILogger<T> CreateLogger<T>() => LoggerFactory?.CreateLogger<T>() 
        ?? throw new InvalidOperationException("LoggerFactory is not available. Ensure logging is configured.");

    /// <summary>
    /// Configures options from a configuration section in appsettings.json.
    /// </summary>
    protected void ConfigureFromSection<TOptions>(string sectionName) where TOptions : class
    {
        if (Configuration == null)
            throw new InvalidOperationException("Configuration is not available.");

        Services.Configure<TOptions>(Configuration.GetSection(sectionName));
    }

    /// <summary>
    /// Configures options with validation.
    /// </summary>
    protected void ConfigureWithValidation<TOptions>(
        Action<TOptions> configure,
        Func<TOptions, bool> validate)
        where TOptions : class, new()
    {
        ArgumentNullException.ThrowIfNull(configure);
        ArgumentNullException.ThrowIfNull(validate);

        Services.Configure(configure);
        Services.PostConfigure<TOptions>(options =>
        {
            if (!validate(options))
            {
                throw new OptionsValidationException(
                    typeof(TOptions).Name,
                    typeof(TOptions),
                    new[] { "Validation failed for configured options." });
            }
        });
    }

    /// <summary>
    /// Gets a configuration value by key.
    /// </summary>
    protected T? GetConfigValue<T>(string key)
    {
        if (Configuration == null)
            throw new InvalidOperationException("Configuration is not available.");

        return Configuration.GetValue<T>(key);
    }

    /// <summary>
    /// Gets a required configuration value by key.
    /// </summary>
    protected T GetRequiredConfigValue<T>(string key)
    {
        var value = GetConfigValue<T>(key);
        if (value == null)
            throw new InvalidOperationException($"Configuration key '{key}' is required but not found.");

        return value;
    }


    /// <summary>
    /// Registers a background service.
    /// </summary>
    protected void AddBackgroundService<T>() where T : class, IHostedService
    {
        Services.AddHostedService<T>();
    }

    /// <summary>
    /// Registers a background service with a factory.
    /// </summary>
    protected void AddBackgroundService(Func<IServiceProvider, IHostedService> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Services.AddSingleton<IHostedService>(sp => factory(sp));
    }

    /// <summary>
    /// Checks if a module is loaded.
    /// </summary>
    protected bool IsModuleLoaded<TModule>() where TModule : IBonModule
        => GetModuleDescriptor<TModule>() != null;

    /// <summary>
    /// Gets the module descriptor for a specific module type.
    /// </summary>
    protected BonModuleDescriptor? GetModuleDescriptor<TModule>() where TModule : IBonModule
        => _moduleContainer?.Modules.FirstOrDefault(m => m.ModuleType == typeof(TModule));

    /// <summary>
    /// Checks if the current environment is Development.
    /// </summary>
    protected bool IsDevelopment()
    {
        return IsEnvironment(Environments.Development);
    }

    /// <summary>
    /// Checks if the current environment is Production.
    /// </summary>
    protected bool IsProduction()
    {
        return IsEnvironment(Environments.Production);
    }

    /// <summary>
    /// Checks if the current environment matches the specified environment.
    /// </summary>
    protected bool IsEnvironment(string environment)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(environment);
        return string.Equals(GetEnvironment(), environment, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Gets the current environment name.
    /// </summary>
    protected string GetEnvironment()
    {
        return ModuleEnvironment.Resolve(_hostEnvironment, Configuration);
    }
}

/// <summary>
/// Attribute for providing module metadata.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public class ModuleInfoAttribute : Attribute
{
    /// <summary>
    /// Gets or sets the module name.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the module version.
    /// </summary>
    public string? Version { get; set; }

    /// <summary>
    /// Gets or sets the module description.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the module author.
    /// </summary>
    public string? Author { get; set; }
}

/// <summary>
/// Represents information about a module.
/// </summary>
public class ModuleInfo
{
    /// <summary>
    /// Gets or sets the module name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the module version.
    /// </summary>
    public string Version { get; set; } = "1.0.0";

    /// <summary>
    /// Gets or sets the module description.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the module author.
    /// </summary>
    public string? Author { get; set; }

    /// <summary>
    /// Gets or sets the module type.
    /// </summary>
    public Type? ModuleType { get; set; }
}

