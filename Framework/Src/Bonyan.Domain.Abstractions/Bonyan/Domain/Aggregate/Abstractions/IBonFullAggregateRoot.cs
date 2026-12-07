using Bonyan.Domain.Audit.Abstractions;

namespace Bonyan.Domain.Aggregate.Abstractions;

public interface IBonFullAggregateRoot<TKey> : IBonFullAggregateRoot, IBonCreationAggregateRoot<TKey>,
    IBonModificationAggregateRoot<TKey>, IBonSoftDeleteAggregateRoot<TKey>
{
}

public interface IBonFullAggregateRoot : IBonFullAuditable, IBonCreationAggregateRoot, IBonModificationAggregateRoot,
    IBonSoftDeleteAggregateRoot
{
}