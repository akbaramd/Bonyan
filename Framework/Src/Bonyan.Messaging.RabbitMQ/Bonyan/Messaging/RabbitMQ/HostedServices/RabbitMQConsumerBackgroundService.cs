using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Bonyan.Messaging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bonyan.Messaging.RabbitMQ.HostedServices;

/// <summary>Resolves each consumer and its message bus in the same execution scope.</summary>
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
        var identity = $"{queue}:{consumerType.FullName}:{typeof(TMessage).FullName}";
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        subscriber.Subscribe<TMessage>(queue, async context =>
        {
            stoppingToken.ThrowIfCancellationRequested();
            try
            {
                using var delivery = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, context.CancellationToken);
                await using var scope = serviceProvider.CreateAsyncScope();
                var inbox = scope.ServiceProvider.GetService<IBonMessageInbox>();
                if (inbox is not null)
                {
                    if (context.MessageId is not { } id || id == Guid.Empty)
                        throw new InvalidOperationException("Inbox-enabled consumers require a stable GUID message ID.");

                    await inbox.ExecuteAsync(key, id, ConsumeAsync, delivery.Token);
                }
                else
                {
                    await ConsumeAsync(scope.ServiceProvider, delivery.Token);
                }
            }
            catch (Exception failure)
            {
                logger.LogError(failure, "Consumer {Consumer} failed for queue {Queue}.", consumerType.Name, queue);
                throw;
            }

            Task ConsumeAsync(IServiceProvider services, CancellationToken token)
            {
                var scopedContext = new BonMessageContext<TMessage>(context.Message, context.CorrelationId,
                    new Dictionary<string, object>(context.Headers), context.ReplyTo, services, context.MessageId, token);
                return ((IBonMessageConsumer<TMessage>)services.GetRequiredService(consumerType)).ConsumeAsync(scopedContext, token);
            }
        });
    }
}
