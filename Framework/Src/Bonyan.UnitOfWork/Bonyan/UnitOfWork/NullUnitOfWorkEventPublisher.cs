namespace Bonyan.UnitOfWork;

public class NullUnitOfWorkEventPublisher : IUnitOfWorkEventPublisher
{
    public Task PublishLocalEventsAsync(
        IEnumerable<UnitOfWorkEventRecord> localEvents,
        CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public Task PublishDistributedEventsAsync(
        IEnumerable<UnitOfWorkEventRecord> distributedEvents,
        CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }
}
