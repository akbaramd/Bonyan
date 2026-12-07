using Bonyan.Domain.Audit.Abstractions;

namespace Bonyan.Domain.Aggregate.Abstractions;

/// <summary>An aggregate with modification audit metadata.</summary>
public interface IBonModificationAggregateRoot : IBonAggregateRoot, IBonModificationAuditable;

public interface IBonModificationAggregateRoot<TKey> : IBonAggregateRoot<TKey>, IBonModificationAggregateRoot;
