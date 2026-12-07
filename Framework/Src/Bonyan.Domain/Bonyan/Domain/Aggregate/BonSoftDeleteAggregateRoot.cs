using Bonyan.Domain.Aggregate.Abstractions;
using Bonyan.Domain.Audit.Abstractions;

namespace Bonyan.Domain.Aggregate;

/// <summary>An aggregate that supports reversible deletion.</summary>
public abstract class BonSoftDeleteAggregateRoot : BonAggregateRoot, IBonSoftDeleteAggregateRoot
{
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }

    /// <summary>Marks this aggregate as deleted. Repeated calls preserve the original timestamp.</summary>
    public void SoftDelete() => SoftDelete(DateTime.UtcNow);

    /// <summary>Marks this aggregate as deleted at the supplied UTC timestamp.</summary>
    public void SoftDelete(DateTime deletedAt) => SoftDeleteState.Delete(this, deletedAt);

    /// <summary>Restores the aggregate and clears the deletion timestamp.</summary>
    public void Restore() => SoftDeleteState.Restore(this);
}

/// <summary>A strongly typed aggregate that supports reversible deletion.</summary>
public abstract class BonSoftDeleteAggregateRoot<TId> : BonAggregateRoot<TId>, IBonSoftDeleteAggregateRoot<TId>
{
    protected BonSoftDeleteAggregateRoot() { }
    protected BonSoftDeleteAggregateRoot(TId id) : base(id) { }

    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }

    /// <summary>Marks this aggregate as deleted. Repeated calls preserve the original timestamp.</summary>
    public void SoftDelete() => SoftDelete(DateTime.UtcNow);

    /// <summary>Marks this aggregate as deleted at the supplied UTC timestamp.</summary>
    public void SoftDelete(DateTime deletedAt) => SoftDeleteState.Delete(this, deletedAt);

    /// <summary>Restores the aggregate and clears the deletion timestamp.</summary>
    public void Restore() => SoftDeleteState.Restore(this);
}

internal static class SoftDeleteState
{
    public static void Delete(IBonSoftDeleteAuditable entity, DateTime deletedAt)
    {
        if (deletedAt.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Deletion time must be UTC.", nameof(deletedAt));

        if (entity.IsDeleted && entity.DeletedAt.HasValue)
            return;

        entity.IsDeleted = true;
        entity.DeletedAt = deletedAt;
    }

    public static void Restore(IBonSoftDeleteAuditable entity)
    {
        entity.IsDeleted = false;
        entity.DeletedAt = null;
    }
}
