namespace Bonyan.Layer.Domain.DomainEvent.Abstractions;

/// <summary>
///     Interface for domain event dispatchers, responsible for dispatching and clearing domain events from aggregates.
/// </summary>
public interface IBonDomainEventDispatcher
{
  /// <summary>
  ///     Dispatches one domain event through the configured transport.
  ///     Aggregate event collection and clearing are owned by the persistence/unit-of-work pipeline.
  /// </summary>
  /// <param name="domainEvent"></param>
  /// <param name="cancellationToken"></param>
  /// <returns>A task that represents the asynchronous operation.</returns>
  Task DispatchAsync<TEvent>(TEvent domainEvent, CancellationToken cancellationToken = default) where TEvent : IBonDomainEvent;
}
