using Bonyan.Messaging.Saga;
using Bonyan.Messaging.Abstractions;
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
        services.Replace(ServiceDescriptor.Singleton<IOutboxDeliveryStore>(sp => sp.GetRequiredService<EfCoreOutboxStore<TDbContext>>()));
        services.TryAddEnumerable(ServiceDescriptor.Transient<IBonUnitOfWorkEventDispatcher, EfCoreOutboxEventDispatcher<TDbContext>>());
        return services;
    }
    /// <summary>Opt in to database-backed consumer deduplication.</summary>
    public static IServiceCollection AddEntityFrameworkInbox<TDbContext>(this IServiceCollection services)
        where TDbContext : IBonInboxDbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.Replace(ServiceDescriptor.Singleton<IBonMessageInbox, EfCoreMessageInbox<TDbContext>>());
        return services;
    }
    /// <summary>Registers a durable saga executor and its inbox/outbox using one context.</summary>
    public static IServiceCollection AddEntityFrameworkSaga<TDbContext>(this IServiceCollection services)
        where TDbContext : IBonSagaDbContext
    {
        services.AddEntityFrameworkOutboxStore<TDbContext>();
        services.AddEntityFrameworkInbox<TDbContext>();
        services.Replace(ServiceDescriptor.Singleton<IBonSagaExecutor, EfCoreSagaExecutor<TDbContext>>());
        return services;
    }
}
