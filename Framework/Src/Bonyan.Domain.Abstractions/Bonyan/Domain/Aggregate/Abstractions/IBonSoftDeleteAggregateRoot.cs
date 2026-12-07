using Bonyan.Domain.Audit.Abstractions;

namespace Bonyan.Domain.Aggregate.Abstractions;

/// <summary>An aggregate with reversible deletion metadata.</summary>
public interface IBonSoftDeleteAggregateRoot : IBonAggregateRoot, IBonSoftDeleteAuditable;

public interface IBonSoftDeleteAggregateRoot<TKey> : IBonAggregateRoot<TKey>, IBonSoftDeleteAggregateRoot;
