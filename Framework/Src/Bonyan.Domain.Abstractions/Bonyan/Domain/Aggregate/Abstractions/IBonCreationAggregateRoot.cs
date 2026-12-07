using Bonyan.Domain.Audit.Abstractions;

namespace Bonyan.Domain.Aggregate.Abstractions;

/// <summary>An aggregate with creation audit metadata.</summary>
public interface IBonCreationAggregateRoot : IBonAggregateRoot, IBonCreationAuditable;

public interface IBonCreationAggregateRoot<TKey> : IBonAggregateRoot<TKey>, IBonCreationAggregateRoot;
