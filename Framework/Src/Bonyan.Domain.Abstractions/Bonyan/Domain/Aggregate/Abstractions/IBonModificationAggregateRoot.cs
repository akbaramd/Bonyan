using Bonyan.Domain.Audit.Abstractions;

namespace Bonyan.Domain.Aggregate.Abstractions;

public interface IBonModificationAggregateRoot<TKey> : IBonAggregateRoot<TKey>, IBonModificationAuditable
{
}