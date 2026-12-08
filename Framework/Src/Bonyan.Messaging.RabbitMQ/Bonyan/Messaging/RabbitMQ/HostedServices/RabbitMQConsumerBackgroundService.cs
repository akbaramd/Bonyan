using System.Reflection;
using Bonyan.Messaging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bonyan.Messaging.RabbitMQ.HostedServices;

/// <summary>Resolves each consumer inside a fresh scope and propagates failures to the broker acknowledgement boundary.</summary>
internal sealed class RabbitMqConsumerBackgroundService(
    IServiceProvider serviceProvider,
    RabbitMQCosnumerTypeAccessor consumerTypes,
    IBonMessageSubscriber subscriber,
    ILogger<RabbitMqConsumerBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        foreach (var mapping in consumerTypes.GetMappings())
        {
            foreach (var contract in mapping.ConsumerType.GetInterfaces().Where(type => type.IsGenericType &&
                type.GetGenericTypeDefinition() == typeof(IBonMessageConsumer<>)))
            {
                GetType().GetMethod(nameof(Register), BindingFlags.NonPublic | BindingFlags.Instance)!
                    .MakeGenericMethod(contract.GenericTypeArguments[0])
                    .Invoke(this, [mapping.QueueName, mapping.ConsumerType, stoppingToken]);
            }
        }

        try { await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken); }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private void Register<TMessage>(string queue, Type consumerType, CancellationToken stoppingToken) where TMessage : class
    {
        subscriber.Subscribe<TMessage>(queue, async context =>
        {
            stoppingToken.ThrowIfCancellationRequested();
            try
            {
                var inbox = serviceProvider.GetService<IBonMessageInbox>();
                if (inbox is not null)
                {
                    if (context.MessageId is not { } id || id == Guid.Empty)
                        throw new InvalidOperationException("Inbox-enabled consumers require a stable GUID message ID.");

                    // Stable, bounded key per queue, consumer contract and message type.
                    var identity = $"{queue}:{consumerType.FullName}:{typeof(TMessage).FullName}";
                    var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(identity)));
                    await inbox.ExecuteAsync(key, id, async (services, token) =>
                        await ((IBonMessageConsumer<TMessage>)services.GetRequiredService(consumerType)).ConsumeAsync(context, token),
                        stoppingToken);
                }
                else
                {
                    await using var scope = serviceProvider.CreateAsyncScope();
                    await ((IBonMessageConsumer<TMessage>)scope.ServiceProvider.GetRequiredService(consumerType))
                        .ConsumeAsync(context, stoppingToken);
                }
            }
            catch (Exception failure)
            {
                logger.LogError(failure, "Consumer {Consumer} failed for queue {Queue}.", consumerType.Name, queue);
                throw;
            }
        });
    }
}
