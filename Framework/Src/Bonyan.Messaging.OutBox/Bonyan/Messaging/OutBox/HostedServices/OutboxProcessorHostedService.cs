using Bonyan.Messaging.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;

namespace Bonyan.Messaging.OutBox.HostedServices;

/// <summary>
/// Delivers persisted messages and acknowledges only after successful publication.
/// Delivery is at-least-once; consumers must deduplicate using the stable outbox identifier.
/// </summary>
public class OutboxProcessorHostedService : BackgroundService
{
    private readonly SemaphoreSlim _processing = new(1, 1);
    private readonly IOutboxStore outboxStore;
    private readonly IBonMessageProducer messageProducer;
    private readonly ILogger<OutboxProcessorHostedService> logger;

    public OutboxProcessorHostedService(IOutboxStore outboxStore, IBonMessageProducer messageProducer,
        ILogger<OutboxProcessorHostedService> logger)
    {
        this.outboxStore = outboxStore ?? throw new ArgumentNullException(nameof(outboxStore));
        this.messageProducer = messageProducer ?? throw new ArgumentNullException(nameof(messageProducer));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessPendingAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception failure)
            {
                logger.LogError(failure, "Outbox polling failed.");
            }

            try { await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    /// <summary>Processes one pending batch. An unacknowledged message remains available for retry.</summary>
    public async Task ProcessPendingAsync(CancellationToken cancellationToken = default)
    {
        await _processing.WaitAsync(cancellationToken);
        try { await ProcessBatchAsync(cancellationToken); }
        finally { _processing.Release(); }
    }

    private async Task ProcessBatchAsync(CancellationToken cancellationToken)
    {
        var messages = await outboxStore.GetPendingMessagesAsync(cancellationToken);
        foreach (var message in messages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var type = Type.GetType(message.MessageType)
                    ?? throw new InvalidOperationException($"Failed to resolve type {message.MessageType}.");
                var payload = JsonConvert.DeserializeObject(message.Payload, type)
                    ?? throw new InvalidOperationException("Failed to deserialize message payload.");
                var headers = JsonConvert.DeserializeObject<Dictionary<string, object>>(message.Headers) ?? [];
                headers["Bonyan.OutboxMessageId"] = message.Id.ToString("D");

                await messageProducer.PublishAsync(message.Destination, payload, headers,
                    message.CorrelationId, message.ReplyQueueName, cancellationToken);
                await outboxStore.DeleteAsync(message.Id, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception failure)
            {
                logger.LogError(failure, "Failed to process outbox message {MessageId}.", message.Id);
            }
        }
    }
}
