using Bonyan.EntityFrameworkCore;
using Bonyan.Messaging.OutBox;
using Bonyan.UnitOfWork;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

public static class BonMessagingOutboxServiceCollectionExtensions
{
    /// <summary>Uses the configured business context for durable transactional outbox enqueue and processing.</summary>
    public static BonMessagingOutBoxConfiguration UseEntityFrameworkCoreStore<TDbContext>(
        this BonMessagingOutBoxConfiguration configuration) where TDbContext : IBonOutBoxDbContext
    {
        ArgumentNullException.ThrowIfNull(configuration);
        configuration.Configuration.Context.Services.AddEntityFrameworkOutboxStore<TDbContext>();
        return configuration;
    }

    public static IServiceCollection AddEntityFrameworkOutboxStore<TDbContext>(this IServiceCollection services)
        where TDbContext : IBonOutBoxDbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        if (services.Any(descriptor => descriptor.ServiceType.IsGenericType &&
            descriptor.ServiceType.GetGenericTypeDefinition() == typeof(EfCoreOutboxStore<>) &&
            descriptor.ServiceType != typeof(EfCoreOutboxStore<TDbContext>)))
            throw new InvalidOperationException("Configure exactly one durable outbox context per application.");
        services.TryAddSingleton<EfCoreOutboxStore<TDbContext>>();
        services.Replace(ServiceDescriptor.Singleton<IOutboxStore>(sp => sp.GetRequiredService<EfCoreOutboxStore<TDbContext>>()));
        services.TryAddEnumerable(ServiceDescriptor.Transient<IBonUnitOfWorkEventDispatcher, EfCoreOutboxEventDispatcher<TDbContext>>());
        return services;
    }
}
