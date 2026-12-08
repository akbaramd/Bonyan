namespace Bonyan.UnitOfWork;

/// <summary>Compatibility publisher for applications with no event transport; never discards queued events.</summary>
public class NullUnitOfWorkEventPublisher : IUnitOfWorkEventPublisher
{
    public Task PublishLocalEventsAsync(IEnumerable<UnitOfWorkEventRecord> localEvents, CancellationToken cancellationToken = default)
        => RejectEvents(localEvents, cancellationToken);

    public Task PublishDistributedEventsAsync(IEnumerable<UnitOfWorkEventRecord> distributedEvents, CancellationToken cancellationToken = default)
        => RejectEvents(distributedEvents, cancellationToken);

    private static Task RejectEvents(IEnumerable<UnitOfWorkEventRecord> events, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(events);
        token.ThrowIfCancellationRequested();
        if (events.Any()) throw new InvalidOperationException("No unit-of-work event transport is configured.");
        return Task.CompletedTask;
    }
}
