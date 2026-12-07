namespace Bonyan.UnitOfWork;

/// <summary>
/// Routes queued unit-of-work events to every registered compatible dispatcher.
/// The unit of work is therefore independent from the actual event transport.
/// </summary>
public sealed class BonUnitOfWorkEventPublisher : IUnitOfWorkEventPublisher
{
    private readonly IReadOnlyList<IBonUnitOfWorkEventDispatcher> _dispatchers;

    public BonUnitOfWorkEventPublisher(IEnumerable<IBonUnitOfWorkEventDispatcher> dispatchers)
    {
        ArgumentNullException.ThrowIfNull(dispatchers);
        _dispatchers = dispatchers.ToArray();
    }

    public Task PublishLocalEventsAsync(
        IEnumerable<UnitOfWorkEventRecord> localEvents,
        CancellationToken cancellationToken = default)
    {
        return PublishAsync(localEvents, BonUnitOfWorkEventChannel.Local, cancellationToken);
    }

    public Task PublishDistributedEventsAsync(
        IEnumerable<UnitOfWorkEventRecord> distributedEvents,
        CancellationToken cancellationToken = default)
    {
        return PublishAsync(distributedEvents, BonUnitOfWorkEventChannel.Distributed, cancellationToken);
    }

    private async Task PublishAsync(
        IEnumerable<UnitOfWorkEventRecord> events,
        BonUnitOfWorkEventChannel channel,
        CancellationToken cancellationToken)
    {
        foreach (var eventRecord in events)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var dispatched = false;
            foreach (var dispatcher in _dispatchers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (channel == BonUnitOfWorkEventChannel.Distributed && eventRecord.UseOutbox && !dispatcher.SupportsTransactionalOutbox)
                    continue;
                if (dispatcher.CanDispatch(eventRecord, channel))
                {
                    await dispatcher.DispatchAsync(eventRecord, channel, cancellationToken);
                    dispatched = true;
                }
            }
            if (!dispatched)
                throw new InvalidOperationException($"No {channel} dispatcher accepts {eventRecord.EventType.FullName}.");
        }
    }
}
