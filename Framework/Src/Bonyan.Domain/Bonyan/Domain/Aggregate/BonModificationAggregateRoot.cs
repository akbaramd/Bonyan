using Bonyan.Domain.Aggregate.Abstractions;

namespace Bonyan.Domain.Aggregate;

public abstract class BonModificationAggregateRoot : BonAggregateRoot, IBonModificationAggregateRoot
{
    public DateTime? ModifiedAt { get; set; } = DateTime.UtcNow;
}

public abstract class BonModificationAggregateRoot<TId> : BonAggregateRoot<TId>,
    IBonModificationAggregateRoot<TId>
{
    public DateTime? ModifiedAt { get; set; } = DateTime.UtcNow;
}