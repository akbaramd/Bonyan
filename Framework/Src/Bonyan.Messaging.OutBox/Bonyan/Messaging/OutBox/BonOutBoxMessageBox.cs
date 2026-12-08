using Bonyan.Domain;
using Bonyan.Messaging.Abstractions;
using Newtonsoft.Json;

namespace Bonyan.Messaging.OutBox;

/// <summary>Enqueues commands and events without opening a connection to the message broker.</summary>
public class BonOutBoxMessageBox : IBonOutBoxBus
{
    private readonly IOutboxStore _store;

    public BonOutBoxMessageBox(IOutboxStore outboxStore)
        => _store = outboxStore ?? throw new ArgumentNullException(nameof(outboxStore));

    // Retained for existing callers; enqueue requires only the store.
    public BonOutBoxMessageBox(IOutboxStore outboxStore, IBonMessageProducer messageProducer,
        BonServiceManager bonServiceManager) : this(outboxStore)
    {
        ArgumentNullException.ThrowIfNull(messageProducer);
        ArgumentNullException.ThrowIfNull(bonServiceManager);
    }

    /// <summary>Request-response cannot be implemented through asynchronous outbox enqueue.</summary>
    public Task<TResponse> SendAsync<TRequest, TResponse>(string destinationServiceName, TRequest request,
        CancellationToken cancellationToken = default)
        where TRequest : class, IMessageRequest<TResponse> where TResponse : class
        => Task.FromException<TResponse>(new NotImplementedException("Outbox does not support request-response. No message was enqueued."));

    public Task SendAsync<TRequest>(string destinationServiceName, TRequest request,
        CancellationToken cancellationToken = default) where TRequest : class, IMessageRequest
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationServiceName);
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(request.CorrelationId)) request.CorrelationId = Guid.NewGuid().ToString();
        request.TargetService = destinationServiceName;
        return _store.AddAsync(CreateMessage(destinationServiceName, request, request.Headers, request.CorrelationId), cancellationToken);
    }

    public Task PublishAsync(IMessageEvent messageEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messageEvent);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(messageEvent.CorrelationId)) messageEvent.CorrelationId = Guid.NewGuid().ToString();
        return _store.AddAsync(CreateMessage("*", messageEvent, messageEvent.Headers, messageEvent.CorrelationId), cancellationToken);
    }

    private static BonOutboxMessage CreateMessage(string destination, object message,
        IDictionary<string, object>? headers, string? correlationId) =>
        BonOutboxMessage.Create(destination, JsonConvert.SerializeObject(message),
            message.GetType().AssemblyQualifiedName!, JsonConvert.SerializeObject(headers ?? new Dictionary<string, object>()),
            null, correlationId);
}
