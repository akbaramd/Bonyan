using System.Text;
using Bonyan.Messaging.Abstractions;
using Newtonsoft.Json;
using RabbitMQ.Client;

namespace Bonyan.Messaging.RabbitMQ;

/// <summary>Serializes access to a confirm-enabled channel and rejects unroutable publications.</summary>
internal sealed class RabbitMqProducer : IBonRabbitMqProducer, IDisposable
{
    private readonly IConnection _connection;
    private readonly object _gate = new();
    private ConfirmChannel? _channel;
    private bool _disposed;

    public RabbitMqProducer(IConnection connection)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _channel = CreateChannel();
    }

    public Task PublishAsync<TMessage>(string serviceName, TMessage message,
        IDictionary<string, object>? headers = null, string? correlationId = null, string? replyQueue = null,
        CancellationToken cancellationToken = default) where TMessage : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();

        var routingKey = RabbitMqRoutingKey.ForMessage(serviceName, message.GetType());
        var body = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(message));
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            var channel = _channel ??= CreateChannel();
            try
            {
                var properties = channel.Model.CreateBasicProperties();
                properties.Persistent = true;
                properties.MessageId = Guid.NewGuid().ToString("D");
                properties.CorrelationId = correlationId ?? Guid.NewGuid().ToString();
                properties.Headers = headers;
                if (headers?.TryGetValue("Bonyan.OutboxMessageId", out var messageId) == true && messageId is string id)
                    properties.MessageId = id;
                if (!string.IsNullOrEmpty(replyQueue)) properties.ReplyTo = replyQueue;

                Volatile.Write(ref channel.Returned, 0);
                channel.Model.BasicPublish(BonMessagingConst.DefaultExchangeName,
                    routingKey,
                    mandatory: true, basicProperties: properties, body: body);

                // A mandatory return precedes its publisher acknowledgement.
                // A confirm alone is insufficient: an unroutable message may also be confirmed.
                channel.Model.WaitForConfirmsOrDie(TimeSpan.FromSeconds(15));
                if (Volatile.Read(ref channel.Returned) != 0)
                    throw new InvalidOperationException("The broker returned an unroutable message.");
            }
            catch (Exception failure)
            {
                // A failed confirm may close the channel or leave its outcome uncertain.
                // Retry on a fresh channel rather than carrying stale return/confirm state.
                _channel = null;
                try { channel.Model.Dispose(); }
                catch (Exception cleanup) { failure.Data["Bonyan.RabbitMQ.ChannelDisposalError"] = cleanup; }
                throw;
            }
        }

        return Task.CompletedTask;
    }

    private ConfirmChannel CreateChannel()
    {
        var channel = new ConfirmChannel(_connection.CreateModel());
        try
        {
            channel.Model.BasicReturn += (_, _) => Volatile.Write(ref channel.Returned, 1);
            channel.Model.ConfirmSelect();
            return channel;
        }
        catch (Exception failure)
        {
            try { channel.Model.Dispose(); }
            catch (Exception cleanup) { failure.Data["Bonyan.RabbitMQ.ChannelDisposalError"] = cleanup; }
            throw;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            var channel = _channel;
            _channel = null;
            channel?.Model.Dispose();
        }
    }

    private sealed class ConfirmChannel(IModel model)
    {
        public IModel Model { get; } = model;
        public int Returned;
    }
}
