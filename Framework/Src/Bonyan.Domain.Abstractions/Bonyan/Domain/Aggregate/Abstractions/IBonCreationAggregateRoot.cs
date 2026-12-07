using Bonyan.Domain.Audit.Abstractions;

namespace Bonyan.Domain.Aggregate.Abstractions;

public interface IBonCreationAggregateRoot<TKey> : IBonAggregateRoot<TKey>, IBonCreationAuditable
{
}

public interface IBonCreationAggregateRoot : IBonAggregateRoot, IBonCreationAuditable
{
}

public interface IBonModificationAggregateRoot : IBonAggregateRoot, IBonModificationAuditable
{
}