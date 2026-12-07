using Bonyan.Layer.Domain.DomainEvent.Abstractions;
using Bonyan.UnitOfWork;

namespace Bonyan.EntityFrameworkCore;

/// <summary>
/// Connects local domain events collected by Entity Framework to the configured
/// domain-event dispatcher. The dispatcher remains replaceable (Mediator today,
/// another in-process or messaging adapter later).
/// </summary>
public sealed class BonDomainEventUnitOfWorkDispatcher : IBonUnitOfWorkEventDispatcher
{
    private readonly IBonDomainEventDispatcher _domainEventDispatcher;

    public BonDomainEventUnitOfWorkDispatcher(IBonDomainEventDispatcher domainEventDispatcher)
    {
        _domainEventDispatcher = domainEventDispatcher;
    }

    public bool CanDispatch(
        UnitOfWorkEventRecord eventRecord,
        BonUnitOfWorkEventChannel channel)
    {
        return channel == BonUnitOfWorkEventChannel.Local &&
               eventRecord.EventData is IBonDomainEvent;
    }

    public Task DispatchAsync(
        UnitOfWorkEventRecord eventRecord,
        BonUnitOfWorkEventChannel channel,
        CancellationToken cancellationToken = default)
    {
        if (eventRecord.EventData is not IBonDomainEvent domainEvent)
        {
            throw new InvalidOperationException(
                $"Event '{eventRecord.EventType.FullName}' is not a domain event.");
        }

        return _domainEventDispatcher.DispatchAsync(domainEvent, cancellationToken);
    }
}
