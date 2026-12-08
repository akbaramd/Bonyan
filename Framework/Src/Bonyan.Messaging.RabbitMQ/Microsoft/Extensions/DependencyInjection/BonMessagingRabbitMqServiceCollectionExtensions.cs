using Bonyan.Messaging;
using Bonyan.Messaging.Abstractions;
using Bonyan.Messaging.RabbitMQ;
using Bonyan.Messaging.RabbitMQ.HostedServices;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RabbitMQ.Client;

namespace Microsoft.Extensions.DependencyInjection;

public static class BonMessagingRabbitMqServiceCollectionExtensions
{
    /// <summary>Registers a lazily created, container-owned connection using the supplied configuration.</summary>
    public static BonMessagingConfiguration AddRabbitMq(
        this BonMessagingConfiguration configuration, Action<BonRabbitMqConfiguration> configureOptions)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(configureOptions);
        var configure = new BonRabbitMqConfiguration(configuration);
        configureOptions(configure);

        var factory = new ConnectionFactory
        {
            HostName = configure.HostName, Port = configure.Port,
            UserName = configure.UserName, Password = configure.Password,
            VirtualHost = configure.VirtualHost, DispatchConsumersAsync = true
        };

        var services = configuration.Context.Services;
        services.TryAddSingleton(configure.ConsumerOptions.Snapshot());
        services.TryAddSingleton<IConnection>(_ =>
        {
            var connection = factory.CreateConnection();
            try
            {
                using var channel = connection.CreateModel();
                channel.ExchangeDeclare(BonMessagingConst.DefaultExchangeName, ExchangeType.Topic, durable: true);
                return connection;
            }
            catch { connection.Dispose(); throw; }
        });

        services.TryAddSingleton<IBonRabbitMqProducer, RabbitMqProducer>();
        services.TryAddSingleton<IBonRabbitMqSubscriber, RabbitMqSubscriber>();
        services.TryAddSingleton<IBonRabbitMqBus, RabbitMqBus>();
        services.Replace(ServiceDescriptor.Singleton<IBonMessageProducer>(sp => sp.GetRequiredService<IBonRabbitMqProducer>()));
        services.Replace(ServiceDescriptor.Singleton<IBonMessageSubscriber>(sp => sp.GetRequiredService<IBonRabbitMqSubscriber>()));

        // Preserve a selected outbox/custom bus. Only the mediator default may be replaced.
        var existingBus = services.LastOrDefault(d => d.ServiceType == typeof(IBonMessageBus) && !d.IsKeyedService);
        if (existingBus is null || existingBus.ImplementationType == typeof(MediatorBonMessageBus))
            services.Replace(ServiceDescriptor.Singleton<IBonMessageBus>(sp => sp.GetRequiredService<IBonRabbitMqBus>()));

        services.AddHostedService<RabbitMqConsumerBackgroundService>();
        services.AddHostedService<RabbitMqSagaBackgroundService>();
        return configuration;
    }
}
