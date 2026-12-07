using Bonyan.Events;

namespace Bonyan.Domain.DomainEvent.Abstractions;

/// <summary>A fact raised by the domain. Dispatch and delivery are infrastructure responsibilities.</summary>
public interface IBonDomainEvent : IBonEvent;
