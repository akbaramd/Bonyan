namespace Bonyan.UnitOfWork;

/// <summary>
/// Identifies the delivery channel of an event queued by a unit of work.
/// </summary>
public enum BonUnitOfWorkEventChannel
{
    Local,
    Distributed
}

/// <summary>
/// A transport-neutral dispatch target for events collected by a unit of work.
/// Implementations may use an in-process mediator, an outbox, or a message broker.
/// A distributed dispatcher receiving an event with <see cref="UnitOfWorkEventRecord.UseOutbox"/>
/// should persist an outbox record in the current transaction rather than publish to a broker directly.
/// </summary>
public interface IBonUnitOfWorkEventDispatcher
{
    bool CanDispatch(UnitOfWorkEventRecord eventRecord, BonUnitOfWorkEventChannel channel);

    Task DispatchAsync(
        UnitOfWorkEventRecord eventRecord,
        BonUnitOfWorkEventChannel channel,
        CancellationToken cancellationToken = default);
}
