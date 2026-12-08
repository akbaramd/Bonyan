using Bonyan.Messaging;
using Bonyan.Messaging.Abstractions;
using Bonyan.Messaging.OutBox;
using Bonyan.Messaging.OutBox.HostedServices;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

public static class BonMessagingOutboxServiceCollectionExtensions
{
    public static BonMessagingConfiguration AddOutbox(this BonMessagingConfiguration configuration,
        Action<BonMessagingOutBoxConfiguration>? action = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        configuration.Context.Services.AddOutboxServices();
        action?.Invoke(new BonMessagingOutBoxConfiguration(configuration));
        return configuration;
    }

    internal static IServiceCollection AddOutboxServices(this IServiceCollection services)
    {
        services.TryAddSingleton<IOutboxStore, InMemoryOutboxStore>();
        services.TryAddSingleton<IOutboxDeliveryStore>(sp => (IOutboxDeliveryStore)sp.GetRequiredService<IOutboxStore>());
        services.TryAddSingleton<IBonMessageProducer, DefaultMessageProducer>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<BonOutboxDeliveryOptions>();
        services.Replace(ServiceDescriptor.Singleton<IBonMessageBus>(sp => new BonOutBoxMessageBox(sp.GetRequiredService<IOutboxStore>())));
        services.AddHostedService<OutboxProcessorHostedService>();
        return services;
    }
}
