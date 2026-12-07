using Bonyan.Domain.DomainEvent.Abstractions;
using Bonyan.Domain.Entity;

namespace Bonyan.Domain.Aggregate.Abstractions;

/// <summary>Defines a domain consistency boundary and its pending events.</summary>
/// <remarks>Aggregate instances are not intended for concurrent mutation.</remarks>
public interface IBonAggregateRoot : IBonEntity
{
    /// <summary>Pending events, ordered by occurrence.</summary>
    IReadOnlyCollection<IBonDomainEvent> DomainEvents { get; }

    /// <summary>Discards all pending events.</summary>
    void ClearEvents();

    /// <summary>
    /// Acknowledges one event after it has been handed to the dispatch pipeline.
    /// Must leave other pending events untouched.
    /// </summary>
    void AcknowledgeEvent(IBonDomainEvent domainEvent);
}

/// <summary>An aggregate with a strongly typed identity.</summary>
public interface IBonAggregateRoot<TKey> : IBonAggregateRoot, IBonEntity<TKey>;
