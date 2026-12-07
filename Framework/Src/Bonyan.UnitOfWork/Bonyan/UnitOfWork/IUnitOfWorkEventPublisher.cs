namespace Bonyan.UnitOfWork;

public interface IUnitOfWorkEventPublisher
{
    Task PublishLocalEventsAsync(
        IEnumerable<UnitOfWorkEventRecord> localEvents,
        CancellationToken cancellationToken = default);

    Task PublishDistributedEventsAsync(
        IEnumerable<UnitOfWorkEventRecord> distributedEvents,
        CancellationToken cancellationToken = default);
}
