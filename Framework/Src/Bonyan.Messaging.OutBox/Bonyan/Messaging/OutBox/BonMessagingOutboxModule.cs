using Bonyan.Messaging.Abstractions;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.Messaging.OutBox;

/// <summary>Registers the outbox transport and its delivery worker.</summary>
public class BonMessagingOutboxModule : BonModule
{
    public BonMessagingOutboxModule() => DependOn<BonMessagingModule>();

    public override ValueTask OnConfigureAsync(BonConfigurationContext context, CancellationToken cancellationToken = default)
    {
        context.Services.AddOutboxServices();
        return base.OnConfigureAsync(context, cancellationToken);
    }
}

/// <summary>Fails closed when no actual broker producer is configured.</summary>
internal sealed class DefaultMessageProducer : IBonMessageProducer
{
    public Task PublishAsync<TMessage>(string serviceName, TMessage message,
        IDictionary<string, object>? headers = null, string? correlationId = null, string? replyQueue = null,
        CancellationToken cancellationToken = default) where TMessage : class
        => Task.FromException(new InvalidOperationException("No broker producer is configured. The outbox message has not been delivered."));
}
