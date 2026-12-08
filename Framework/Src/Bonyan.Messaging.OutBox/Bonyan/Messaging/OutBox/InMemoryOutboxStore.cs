using System.Collections.Concurrent;
using Bonyan.Domain;

namespace Bonyan.Messaging.OutBox;

/// <summary>Non-durable development store. Does not participate in database transactions.</summary>
public class InMemoryOutboxStore : IOutboxStore
{
    private readonly ConcurrentDictionary<Guid, BonOutboxMessage> _store = new();

    public Task AddAsync(BonOutboxMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();
        if (!_store.TryAdd(message.Id, message))
            throw new InvalidOperationException($"Outbox message {message.Id} already exists.");
        return Task.CompletedTask;
    }

    public Task<IEnumerable<BonOutboxMessage>> GetPendingMessagesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IEnumerable<BonOutboxMessage>>(_store.Values.OrderBy(message => message.CreatedAt).ThenBy(message => message.Id).ToArray());
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _store.TryRemove(id, out _);
        return Task.CompletedTask;
    }
}
