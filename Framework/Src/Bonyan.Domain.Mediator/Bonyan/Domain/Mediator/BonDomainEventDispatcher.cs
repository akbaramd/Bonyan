using Bonyan.Domain.DomainEvent.Abstractions;
using Bonyan.Mediators;

namespace Bonyan.Domain.Mediator;

/// <summary>Dispatches domain events through the configured mediator in registration order.</summary>
public sealed class BonDomainEventDispatcher(IBonMediator mediator) : IBonDomainEventDispatcher
{
    public Task DispatchAsync<TEvent>(TEvent domainEvent, CancellationToken cancellationToken = default)
        where TEvent : IBonDomainEvent
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return mediator.PublishSequentialAsync(domainEvent, cancellationToken);
    }
}
