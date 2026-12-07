using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.DependencyInjection.Events;

/// <summary>
/// Holds actions that run when a service is activated; keyed by service descriptor.
/// </summary>
public class BonServiceActivatedActionList
{
    private readonly List<(Type? serviceType, Type? implementationType, object? key, bool matchAnyKey, Action<IOnServiceActivatedContext> action)> _actions = new();

    /// <summary>
    /// Gets actions for the given descriptor (matching service type, implementation type, and key).
    /// </summary>
    public IEnumerable<Action<IOnServiceActivatedContext>> GetActions(ServiceDescriptor serviceDescriptor)
    {
        ArgumentNullException.ThrowIfNull(serviceDescriptor);
        var descriptorType = serviceDescriptor.IsKeyedService
            ? serviceDescriptor.KeyedImplementationType
            : serviceDescriptor.ImplementationType;
        foreach (var (serviceType, implementationType, key, matchAnyKey, action) in _actions)
        {
            if ((serviceType == null || serviceType == serviceDescriptor.ServiceType) &&
                (implementationType == null || implementationType == descriptorType) &&
                (matchAnyKey || Equals(key, serviceDescriptor.ServiceKey)))
            {
                yield return action;
            }
        }
    }

    /// <summary>
    /// Adds an action that runs when a service of type <typeparamref name="T"/> is activated.
    /// </summary>
    public void Add<T>(Action<IOnServiceActivatedContext> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _actions.Add((typeof(T), null, null, true, action));
    }

    /// <summary>
    /// Adds an action that runs when any service matching the descriptor is activated.
    /// </summary>
    public void Add(ServiceDescriptor serviceDescriptor, Action<IOnServiceActivatedContext> action)
    {
        ArgumentNullException.ThrowIfNull(serviceDescriptor);
        ArgumentNullException.ThrowIfNull(action);
        var implementationType = serviceDescriptor.IsKeyedService
            ? serviceDescriptor.KeyedImplementationType
            : serviceDescriptor.ImplementationType;
        _actions.Add((serviceDescriptor.ServiceType, implementationType, serviceDescriptor.ServiceKey, false, action));
    }
}
