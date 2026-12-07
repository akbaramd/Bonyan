using Bonyan.Domain.DomainEvent.Abstractions;
using Bonyan.Domain.Entity;

namespace Bonyan.Domain.Aggregate.Abstractions;

public interface IBonAggregateRoot : IBonEntity
{
    public IReadOnlyCollection<IBonDomainEvent> DomainEvents { get; }
    public void ClearEvents();
}

public interface IBonAggregateRoot<TKey> : IBonAggregateRoot, IBonEntity<TKey>
{
}