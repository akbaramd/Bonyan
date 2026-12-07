using Bonyan.Domain.Aggregate.Abstractions;

namespace Bonyan.Domain.Aggregate;

/// <summary>An aggregate with creation, modification and soft-deletion metadata.</summary>
public abstract class BonFullAggregateRoot : BonSoftDeleteAggregateRoot, IBonFullAggregateRoot
{
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ModifiedAt { get; set; }

    /// <summary>Records a modification using the current UTC time.</summary>
    public void UpdateModifiedDate() => ModifiedAt = DateTime.UtcNow;
}

/// <summary>A strongly typed aggregate with full audit metadata.</summary>
public abstract class BonFullAggregateRoot<TId> : BonSoftDeleteAggregateRoot<TId>, IBonFullAggregateRoot<TId>
{
    protected BonFullAggregateRoot() { }

    protected BonFullAggregateRoot(TId id) : base(id) { }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ModifiedAt { get; set; }

    /// <summary>Records a modification using the current UTC time.</summary>
    public void UpdateModifiedDate() => ModifiedAt = DateTime.UtcNow;

    /// <summary>Initializes an unset creation timestamp.</summary>
    protected void SetCreationDate(DateTime creationDate)
    {
        if (CreatedAt == default)
            CreatedAt = creationDate;
    }
}
