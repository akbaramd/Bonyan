using Bonyan.Domain.DomainEvent.Abstractions;

namespace Bonyan.Domain.Events;

public abstract class BonDomainEvent : IBonDomainEvent
{
  /// <summary>
  ///     Initializes a new instance of the <see cref="BonDomainEvent" /> class.
  /// </summary>
  protected BonDomainEvent()
    {
        DateOccurred = DateTime.UtcNow;
    }

  /// <summary>
  ///     Gets or sets the date and time when the event occurred.
  /// </summary>
  public DateTime DateOccurred { get; protected set; } = DateTime.UtcNow;
}