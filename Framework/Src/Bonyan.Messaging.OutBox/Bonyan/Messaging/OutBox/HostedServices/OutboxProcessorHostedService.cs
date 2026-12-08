using Bonyan.Domain;
using Bonyan.Messaging.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;

namespace Bonyan.Messaging.OutBox.HostedServices;

/// <summary>Claims one message at a time; only its current lease can acknowledge or reschedule it.</summary>
public class OutboxProcessorHostedService : BackgroundService
{
    private readonly SemaphoreSlim _processing = new(1, 1);
    private readonly IOutboxDeliveryStore _store;
    private readonly IBonMessageProducer _producer;
    private readonly ILogger<OutboxProcessorHostedService> _logger;
    private readonly BonOutboxDeliveryOptions _options;
    private readonly TimeProvider _clock;

    public OutboxProcessorHostedService(IOutboxStore outboxStore, IBonMessageProducer messageProducer,
        ILogger<OutboxProcessorHostedService> logger, IOptions<BonOutboxDeliveryOptions>? options = null,
        TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(outboxStore);
        _store = outboxStore as IOutboxDeliveryStore ??
            throw new InvalidOperationException("The outbox store must implement fenced delivery operations.");
        _producer = messageProducer ?? throw new ArgumentNullException(nameof(messageProducer));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _options = (options?.Value ?? new()).Snapshot();
        _clock = clock ?? TimeProvider.System;
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await ProcessBatchAsync(stoppingToken) == _options.BatchSize) continue;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception failure) { _logger.LogError(failure, "Outbox polling failed."); }

            try { await Task.Delay(_options.PollInterval, _clock, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    /// <summary>Processes at most one configured batch; messages are not leased while waiting for earlier messages.</summary>
    public async Task ProcessPendingAsync(CancellationToken cancellationToken = default)
        => await ProcessBatchAsync(cancellationToken);

    private async Task<int> ProcessBatchAsync(CancellationToken cancellationToken)
    {
        await _processing.WaitAsync(cancellationToken);
        try
        {
            var concurrency = Math.Min(_options.MaxConcurrentDeliveries, _options.BatchSize);
            if (concurrency == 1)
            {
                var count = 0;
                for (; count < _options.BatchSize; count++)
                {
                    if (!await ClaimAndDeliverAsync(cancellationToken)) break;
                }
                return count;
            }

            // Each lane claims just before publishing, with separate UoWs inside the store.
            // Never share a DbContext between deliveries or lease an entire waiting batch.
            var slots = 0;
            var processed = 0;
            var tasks = new Task[concurrency];
            for (var index = 0; index < tasks.Length; index++) tasks[index] = RunLaneAsync();
            await Task.WhenAll(tasks);
            return processed;

            async Task RunLaneAsync()
            {
                while (Interlocked.Increment(ref slots) <= _options.BatchSize)
                {
                    if (!await ClaimAndDeliverAsync(cancellationToken)) return;
                    Interlocked.Increment(ref processed);
                }
            }
        }
        finally { _processing.Release(); }
    }

    private async Task<bool> ClaimAndDeliverAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var message = await _store.ClaimAsync(Now, _options.LeaseDuration, _options.MaxAttempts, cancellationToken);
        if (message is null) return false;
        await DeliverAsync(message, cancellationToken);
        return true;
    }

    private async Task DeliverAsync(BonOutboxMessage message, CancellationToken cancellationToken)
    {
        var leaseId = message.LeaseId ?? throw new InvalidOperationException("A claimed message must have a lease.");
        if (!await _store.RenewAsync(message.Id, leaseId, Now, _options.LeaseDuration, cancellationToken)) return;
        using var delivery = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var stopRenewal = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var renewal = RenewWhileDeliveringAsync(message.Id, leaseId, delivery, stopRenewal.Token);
        Exception? failure = null;
        try
        {
            var type = Type.GetType(message.MessageType)
                ?? throw new InvalidOperationException("The stored message type cannot be resolved.");
            if (!typeof(IMessageEvent).IsAssignableFrom(type) && !typeof(IMessageRequest).IsAssignableFrom(type))
                throw new InvalidOperationException("The stored type is not a messaging contract.");

            var payload = JsonConvert.DeserializeObject(message.Payload, type)
                ?? throw new InvalidOperationException("The stored message is empty.");
            var headers = JsonConvert.DeserializeObject<Dictionary<string, object>>(message.Headers) ?? [];
            headers["Bonyan.OutboxMessageId"] = message.Id.ToString("D");
            await _producer.PublishAsync(message.Destination, payload, headers,
                message.CorrelationId, message.ReplyQueueName, delivery.Token);
        }
        catch (Exception error) { failure = error; }
        finally
        {
            await stopRenewal.CancelAsync();
            await renewal;
        }

        cancellationToken.ThrowIfCancellationRequested();
        // Lease loss is an unknown delivery outcome; never acknowledge with a stale token.
        if (delivery.IsCancellationRequested) return;
        if (failure is null)
        {
            if (!await _store.AcknowledgeAsync(message.Id, leaseId, Now, cancellationToken))
                _logger.LogWarning("Outbox acknowledgement lost its lease for {MessageId}.", message.Id);
            return;
        }

        _logger.LogError(failure, "Outbox delivery failed for {MessageId}, attempt {Attempt}.", message.Id, message.Attempts);
        var now = Now;
        // Persist a bounded error category, not broker credentials or payload content.
        await _store.FailAsync(message.Id, leaseId, now, _options.NextAttempt(now, message.Attempts),
            failure.GetType().Name, cancellationToken);
    }

    private async Task RenewWhileDeliveringAsync(Guid id, Guid leaseId, CancellationTokenSource delivery, CancellationToken token)
    {
        using var timer = new PeriodicTimer(_options.LeaseDuration / 3, _clock);
        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                if (await _store.RenewAsync(id, leaseId, Now, _options.LeaseDuration, token)) continue;
                await delivery.CancelAsync();
                return;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception failure)
        {
            _logger.LogError(failure, "Outbox lease renewal failed for {MessageId}.", id);
            await delivery.CancelAsync();
        }
    }
}
