using Bonyan.Domain.Aggregate.Abstractions;

namespace Bonyan.Domain.Aggregate;

public abstract class BonSoftDeleteAggregateRoot<TId> : BonAggregateRoot<TId>,
    IBonSoftDeleteAggregateRoot<TId>
{
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
}

public abstract class BonSoftDeleteAggregateRoot : BonAggregateRoot, IBonSoftDeleteAggregateRoot
{
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
}