using Bonyan.Domain.Aggregate.Abstractions;
using Bonyan.Domain.DomainEvent.Abstractions;
using Bonyan.Domain.Entities;

namespace Bonyan.Domain.Aggregate;

/// <summary>
/// A consistency boundary that records events in the order they occur.
/// Events are dispatched by the surrounding unit of work, not by the aggregate.
/// </summary>
public abstract class BonAggregateRoot : BonEntity, IBonAggregateRoot
{
    private readonly DomainEventCollection _events = new();

    /// <inheritdoc />
    public IReadOnlyCollection<IBonDomainEvent> DomainEvents => _events.Snapshot();

    /// <inheritdoc />
    public void ClearEvents() => _events.Clear();

    /// <inheritdoc />
    public void AcknowledgeEvent(IBonDomainEvent domainEvent) => _events.Remove(domainEvent);

    /// <summary>Records an event after the domain state transition succeeds.</summary>
    protected void AddDomainEvent(IBonDomainEvent bonDomainEvent) => _events.Add(bonDomainEvent);

    /// <summary>Discards all pending events.</summary>
    public void ClearDomainEvents() => ClearEvents();

    /// <summary>Discards one occurrence of the specified event instance.</summary>
    protected void RemoveDomainEvent(IBonDomainEvent bonDomainEvent) => _events.Remove(bonDomainEvent);
}

/// <summary>A consistency boundary with a strongly typed identity.</summary>
public abstract class BonAggregateRoot<TKey> : BonEntity<TKey>, IBonAggregateRoot<TKey>
{
    private readonly DomainEventCollection _events = new();

    protected BonAggregateRoot() { }

    protected BonAggregateRoot(TKey id) : base(id) { }

    /// <inheritdoc />
    public IReadOnlyCollection<IBonDomainEvent> DomainEvents => _events.Snapshot();

    /// <inheritdoc />
    public void ClearEvents() => _events.Clear();

    /// <inheritdoc />
    public void AcknowledgeEvent(IBonDomainEvent domainEvent) => _events.Remove(domainEvent);

    /// <summary>Records an event after the domain state transition succeeds.</summary>
    protected void AddDomainEvent(IBonDomainEvent bonDomainEvent) => _events.Add(bonDomainEvent);

    /// <summary>Discards all pending events.</summary>
    public void ClearDomainEvents() => ClearEvents();

    /// <summary>Discards one occurrence of the specified event instance.</summary>
    protected void RemoveDomainEvent(IBonDomainEvent bonDomainEvent) => _events.Remove(bonDomainEvent);
}

/// <summary>Owns the ordered event buffer shared by both aggregate forms.</summary>
internal sealed class DomainEventCollection
{
    private readonly List<IBonDomainEvent> _events = [];

    public IReadOnlyCollection<IBonDomainEvent> Snapshot() =>
        _events.Count == 0 ? [] : Array.AsReadOnly(_events.ToArray());

    public void Add(IBonDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        _events.Add(domainEvent);
    }

    public void Remove(IBonDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        // Equal record values can represent separate occurrences.
        var index = _events.FindIndex(candidate => ReferenceEquals(candidate, domainEvent));
        if (index >= 0)
            _events.RemoveAt(index);
    }

    public void Clear() => _events.Clear();
}
