using Bonyan.Collections;
using Bonyan.Core;
using Bonyan.DependencyInjection.Interception;
using JetBrains.Annotations;

namespace Bonyan.DependencyInjection.Events;

/// <summary>
/// Default implementation of <see cref="IOnServiceRegisteredContext"/>.
/// </summary>
public class OnServiceRegisteredContext : IOnServiceRegisteredContext
{
    /// <inheritdoc />
    public virtual Type ServiceType { get; }

    /// <inheritdoc />
    public virtual Type ImplementationType { get; }

    /// <inheritdoc />
    public virtual object? ServiceKey { get; }

    /// <inheritdoc />
    public virtual ITypeList<IBonInterceptor> Interceptors { get; }

    public OnServiceRegisteredContext(Type serviceType, [NotNull] Type implementationType, object? serviceKey = null)
    {
        ServiceType = Check.NotNull(serviceType, nameof(serviceType));
        ImplementationType = Check.NotNull(implementationType, nameof(implementationType));
        ServiceKey = serviceKey;
        Interceptors = new TypeList<IBonInterceptor>();
    }
}
