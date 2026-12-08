using Bonyan.UnitOfWork;
using Bonyan.Domain;

namespace Bonyan.Messaging.OutBox;

/// <summary>Non-durable development store; all delivery transitions are atomic within this process.</summary>
public class InMemoryOutboxStore : IOutboxDeliveryStore
{
    private readonly IBonAmbientBonUnitOfWork? _ambient;
    public InMemoryOutboxStore() { }
    public InMemoryOutboxStore(IBonAmbientBonUnitOfWork ambient) => _ambient = ambient;

    private readonly object _gate = new();
    private readonly Dictionary<Guid, BonOutboxMessage> _store = [];

    public Task AddAsync(BonOutboxMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (_ambient?.GetCurrentByChecking() is { } owner && owner.Options.IsTransactional)
        {
            var failure = new InvalidOperationException("The in-memory outbox cannot enlist in a database transaction.");
            owner.MarkRollbackOnly(failure);
            throw failure;
        }
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
            if (!_store.TryAdd(message.Id, message.Snapshot())) throw new InvalidOperationException($"Duplicate outbox message {message.Id}.");
        return Task.CompletedTask;
    }

    public Task<IEnumerable<BonOutboxMessage>> GetPendingMessagesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate) return Task.FromResult<IEnumerable<BonOutboxMessage>>(_store.Values.Where(m => m.DeadLetteredAtUtc == null)
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).Take(100).Select(m => m.Snapshot()).ToArray());
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
            if (_store.TryGetValue(id, out var message) && message.LeaseId is null) _store.Remove(id);
        return Task.CompletedTask;
    }

    public Task<BonOutboxMessage?> ClaimAsync(DateTime now, TimeSpan leaseDuration, int maxAttempts, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxAttempts);
        if (leaseDuration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(leaseDuration));
        lock (_gate)
        {
            var available = _store.Values.Where(m => m.DeadLetteredAtUtc is null &&
                (m.LeaseUntilUtc is null || m.LeaseUntilUtc <= now) &&
                (m.NextAttemptAtUtc is null || m.NextAttemptAtUtc <= now)).ToArray();
            foreach (var exhausted in available.Where(m => m.Attempts >= maxAttempts))
                exhausted.Fail(now, null, "Delivery attempts exhausted; previous delivery outcome may be unknown.");
            var message = available.Where(m => m.DeadLetteredAtUtc is null)
                .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).FirstOrDefault();
            message?.Claim(Guid.NewGuid(), now + leaseDuration);
            return Task.FromResult(message?.Snapshot());
        }
    }

    public Task<bool> RenewAsync(Guid id, Guid leaseId, DateTime now, TimeSpan leaseDuration, CancellationToken cancellationToken = default)
    {
        if (leaseDuration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(leaseDuration));
        return Mutate(id, leaseId, now, m => m.Renew(now + leaseDuration), cancellationToken);
    }

    public Task<bool> AcknowledgeAsync(Guid id, Guid leaseId, DateTime now, CancellationToken cancellationToken = default)
        => Mutate(id, leaseId, now, _ => _store.Remove(id), cancellationToken);

    public Task<bool> FailAsync(Guid id, Guid leaseId, DateTime now, DateTime? nextAttempt, string error, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(error);
        return Mutate(id, leaseId, now, m => m.Fail(now, nextAttempt, error[..Math.Min(error.Length, 1024)]), cancellationToken);
    }

    public Task<IReadOnlyList<BonOutboxMessage>> GetDeadLettersAsync(int limit = 100, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        lock (_gate) return Task.FromResult<IReadOnlyList<BonOutboxMessage>>(_store.Values.Where(m => m.DeadLetteredAtUtc != null)
            .OrderBy(m => m.DeadLetteredAtUtc).ThenBy(m => m.Id).Take(limit).Select(m => m.Snapshot()).ToArray());
    }

    public Task<bool> RequeueAsync(Guid id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_store.TryGetValue(id, out var message) || message.DeadLetteredAtUtc is null) return Task.FromResult(false);
            message.Requeue();
            return Task.FromResult(true);
        }
    }

    private Task<bool> Mutate(Guid id, Guid leaseId, DateTime now, Action<BonOutboxMessage> action, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_store.TryGetValue(id, out var message) || message.LeaseId != leaseId || message.LeaseUntilUtc <= now ||
                message.LeaseUntilUtc is null || message.DeadLetteredAtUtc is not null) return Task.FromResult(false);
            action(message);
            return Task.FromResult(true);
        }
    }
}
