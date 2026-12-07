using Bonyan.Domain.Audit.Abstractions;

namespace Bonyan.Domain.Aggregate.Abstractions;

public interface IBonSoftDeleteAggregateRoot : IBonAggregateRoot, IBonSoftDeleteAuditable
{
}

public interface IBonSoftDeleteAggregateRoot<TKey> : IBonAggregateRoot<TKey>, IBonSoftDeleteAuditable
{
}