using System.Text;
using Bonyan.Messaging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Bonyan.Messaging.RabbitMQ;

/// <summary>Owns one consumer channel; acknowledges only after the registered operation succeeds.</summary>
internal sealed class RabbitMqSubscriber : IBonRabbitMqSubscriber
{
    private readonly IModel _channel;
    private readonly IServiceProvider _services;
    private readonly ILogger<RabbitMqSubscriber>? _logger;
    private readonly object _gate = new();
    private readonly BonRabbitMqConsumerOptions _options;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly CancellationToken _shutdownToken;
    private readonly HashSet<string> _queues = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public RabbitMqSubscriber(IConnection connection, IServiceProvider serviceProvider)
    {
        ArgumentNullException.ThrowIfNull(connection);
        _services = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        _logger = _services.GetService<ILogger<RabbitMqSubscriber>>();
        _options = (_services.GetService<BonRabbitMqConsumerOptions>() ?? new()).Snapshot();
        _shutdownToken = _shutdown.Token;
        _channel = connection.CreateModel();
        try { _channel.BasicQos(prefetchSize: 0, prefetchCount: 10, global: false); }
        catch { _channel.Dispose(); throw; }
    }

    public void Subscribe<TMessage>(string queueName, Func<BonMessageContext<TMessage>, Task> handler,
        bool isTemporary = false) where TMessage : class
    {
        RabbitMqRoutingKey.ValidateQueue(queueName);
        ArgumentNullException.ThrowIfNull(handler);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_queues.Contains(queueName)) throw new InvalidOperationException($"Queue {queueName} already has a subscription.");

            IDictionary<string, object>? arguments = null;
            if (_options.UseQuorumQueues && !isTemporary)
            {
                if (queueName.EndsWith(".dead", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("The .dead suffix is reserved for dead-letter queues.", nameof(queueName));
                var deadQueue = queueName + ".dead";
                _channel.QueueDeclare(deadQueue, durable: true, exclusive: false, autoDelete: false,
                    arguments: new Dictionary<string, object> { ["x-queue-type"] = "quorum" });
                arguments = new Dictionary<string, object>
                {
                    ["x-queue-type"] = "quorum",
                    ["x-delivery-limit"] = _options.DeliveryLimit,
                    ["x-overflow"] = "reject-publish",
                    ["x-dead-letter-exchange"] = "",
                    ["x-dead-letter-routing-key"] = deadQueue
                };
            }
            _channel.QueueDeclare(queue: queueName, durable: !isTemporary, exclusive: isTemporary,
                autoDelete: isTemporary, arguments: arguments);
            _channel.QueueBind(queueName, BonMessagingConst.DefaultExchangeName, RabbitMqRoutingKey.ForMessage(queueName, typeof(TMessage)));
            // Remove the binding used by older Bonyan versions, which also matched direct destinations.
            _channel.QueueUnbind(queueName, BonMessagingConst.DefaultExchangeName, $"*.{typeof(TMessage).FullName}".ToLowerInvariant(), null);
            if (!isTemporary)
                _channel.QueueBind(queueName, BonMessagingConst.DefaultExchangeName, RabbitMqRoutingKey.ForMessage("*", typeof(TMessage)));

            var consumer = new AsyncEventingBasicConsumer(_channel);
            consumer.Received += async (_, delivery) => await ReceiveAsync(delivery, handler);
            _channel.BasicConsume(queue: queueName, autoAck: false, consumer: consumer);
            _queues.Add(queueName);
        }
    }

    private async Task ReceiveAsync<TMessage>(BasicDeliverEventArgs delivery,
        Func<BonMessageContext<TMessage>, Task> handler) where TMessage : class
    {
        try
        {
            var message = JsonConvert.DeserializeObject<TMessage>(Encoding.UTF8.GetString(delivery.Body.Span))
                ?? throw new InvalidOperationException("The delivered message has no payload.");
            await using var scope = _services.CreateAsyncScope();
            var properties = delivery.BasicProperties;
            var context = new BonMessageContext<TMessage>(message, properties.CorrelationId ?? string.Empty,
                properties.Headers, properties.ReplyTo ?? string.Empty, scope.ServiceProvider,
                Guid.TryParse(properties.MessageId, out var id) ? id : null, _shutdownToken);
            await handler(context);
        }
        catch (Exception failure)
        {
            _logger?.LogError(failure, "RabbitMQ delivery {DeliveryTag} failed.", delivery.DeliveryTag);
            // Delay failed deliveries to avoid a tight redelivery loop; quorum queues count rejects.
            try { await Task.Delay(_options.FailureDelay, _shutdownToken); }
            catch (OperationCanceledException) when (_shutdownToken.IsCancellationRequested) { return; }
            lock (_gate)
                if (!_disposed) _channel.BasicReject(delivery.DeliveryTag, requeue: true);
            return;
        }

        // If ACK itself fails, do not claim the operation failed or issue a second acknowledgement.
        lock (_gate)
            if (!_disposed) _channel.BasicAck(delivery.DeliveryTag, multiple: false);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _queues.Clear();
        }
        try { _shutdown.Cancel(); }
        finally
        {
            try { _channel.Dispose(); }
            finally { _shutdown.Dispose(); }
        }
    }
}
