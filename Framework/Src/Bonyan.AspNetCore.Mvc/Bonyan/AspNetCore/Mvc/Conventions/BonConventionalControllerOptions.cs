using System.Reflection;
using Bonyan.Layer.Application.Services;

namespace Bonyan.AspNetCore.Mvc.Conventions;

/// <summary>
/// Configures automatic HTTP API controllers for Bonyan application services.
/// </summary>
public sealed class BonConventionalControllerOptions
{
    private readonly HashSet<Assembly> _assemblies = new();
    private readonly HashSet<Type> _controllerTypes = new();

    public bool AutoDiscoverApplicationServices { get; set; } = true;

    public string ApiPrefix { get; set; } = "api";

    public string RootPath { get; set; } = "app";

    public string ApiDescriptionPath { get; set; } = "/api/bonyan/application-services";

    public bool RequireAuthorizationByDefault { get; set; }

    public bool IncludeMethodsWithoutServiceContract { get; set; } = true;

    public Func<Type, bool>? TypePredicate { get; set; }

    public Func<Type, string, string>? ControllerNameNormalizer { get; set; }

    public Func<MethodInfo, string, string, string>? ActionNameNormalizer { get; set; }

    public IReadOnlyCollection<Assembly> Assemblies => _assemblies;

    public IReadOnlyCollection<Type> ControllerTypes => _controllerTypes;

    public void AddAssembly(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        _assemblies.Add(assembly);
    }

    internal void Initialize(IEnumerable<Assembly> discoveredAssemblies)
    {
        if (AutoDiscoverApplicationServices)
        {
            foreach (var assembly in discoveredAssemblies)
            {
                AddAssembly(assembly);
            }
        }

        _controllerTypes.Clear();

        foreach (var assembly in _assemblies)
        {
            foreach (var type in GetLoadableTypes(assembly))
            {
                if (IsRemoteController(type))
                {
                    _controllerTypes.Add(type);
                }
            }
        }
    }

    internal bool IsRemoteController(Type type)
    {
        if (!type.IsClass || !type.IsPublic || type.IsAbstract || type.IsGenericTypeDefinition)
        {
            return false;
        }

        if (!typeof(IBonApplicationService).IsAssignableFrom(type))
        {
            return false;
        }

        if (TypePredicate != null && !TypePredicate(type))
        {
            return false;
        }

        return GetRemoteServiceAttribute(type)?.IsEnabled != false;
    }

    internal static BonRemoteServiceAttribute? GetRemoteServiceAttribute(Type type)
    {
        var attribute = type.GetCustomAttribute<BonRemoteServiceAttribute>(true);
        if (attribute != null)
        {
            return attribute;
        }

        return type
            .GetInterfaces()
            .Where(i => typeof(IBonRemoteService).IsAssignableFrom(i))
            .Select(i => i.GetCustomAttribute<BonRemoteServiceAttribute>(true))
            .FirstOrDefault(a => a != null);
    }

    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.Where(type => type != null).Cast<Type>();
        }
    }
}
