using Bonyan.Domain;

namespace Bonyan.Messaging.OutBox;

/// <summary>Atomic, fenced delivery operations. All timestamps are UTC; a stale lease may never acknowledge a message.</summary>
public interface IOutboxDeliveryStore : IOutboxStore
{
    Task<BonOutboxMessage?> ClaimAsync(DateTime now, TimeSpan leaseDuration, int maxAttempts, CancellationToken cancellationToken = default);
    Task<bool> RenewAsync(Guid id, Guid leaseId, DateTime now, TimeSpan leaseDuration, CancellationToken cancellationToken = default);
    Task<bool> AcknowledgeAsync(Guid id, Guid leaseId, DateTime now, CancellationToken cancellationToken = default);
    Task<bool> FailAsync(Guid id, Guid leaseId, DateTime now, DateTime? nextAttempt, string error, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<BonOutboxMessage>> GetDeadLettersAsync(int limit = 100, CancellationToken cancellationToken = default);
    Task<bool> RequeueAsync(Guid id, CancellationToken cancellationToken = default);
}
