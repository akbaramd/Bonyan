using Bonyan.Domain.DomainEvent.Abstractions;

namespace Bonyan.Domain.Events;

/// <summary>A fact that occurred within the domain.</summary>
public abstract class BonDomainEvent : IBonDomainEvent
{
    protected BonDomainEvent() : this(DateTime.UtcNow) { }

    /// <summary>Creates an event at a known UTC time, including during replay or testing.</summary>
    protected BonDomainEvent(DateTime dateOccurred)
    {
        if (dateOccurred.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Event time must be UTC.", nameof(dateOccurred));
        DateOccurred = dateOccurred;
    }

    /// <summary>The UTC time at which this event occurred.</summary>
    public DateTime DateOccurred { get; }
}
