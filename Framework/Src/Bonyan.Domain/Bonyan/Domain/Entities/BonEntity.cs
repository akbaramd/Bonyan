using Bonyan.Domain.Entity;
using Bonyan.MultiTenant;
using System.Runtime.CompilerServices;

namespace Bonyan.Domain.Entities;

/// <summary>
///     Base class for all entities in the domain, providing a method to retrieve the entity's keys.
/// </summary>
public abstract class BonEntity : IBonEntity, IEquatable<BonEntity>
{
    protected BonEntity()
    {
        BonEntityHelper.TrySetTenantId(this);
    }

    /// <summary>
    ///     Gets the key that identifies the entity.
    /// </summary>
    /// <returns>An object representing the entity's key(s).</returns>
    public abstract object? GetKey();

    /// <summary>
    ///     Determines whether the current entity is equal to another entity.
    /// </summary>
    /// <param name="other">The other entity to compare with.</param>
    /// <returns>True if the entities are equal; otherwise, false.</returns>
    public bool Equals(BonEntity? other)
    {
        return BonEntityHelper.EntityEquals(this, other);
    }

    public override bool Equals(object? obj)
    {
        if (obj is BonEntity other)
            return Equals(other);

        return false;
    }

    public override int GetHashCode()
    {
        // Identity is mutable until the entity is persisted; do not use a
        // transient entity as a hash key across identifier assignment.
        if (BonEntityHelper.HasDefaultKey(this))
            return RuntimeHelpers.GetHashCode(this);
        return HashCode.Combine(GetType(), GetKey(), (this as IBonMultiTenant)?.TenantId);
    }

    public static bool operator ==(BonEntity? left, BonEntity? right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left is null || right is null) return false;

        return left.Equals(right);
    }

    public static bool operator !=(BonEntity? left, BonEntity? right)
    {
        return !(left == right);
    }

    /// <summary>
    ///     Provides a string representation of the entity's key(s) for debugging.
    /// </summary>
    public override string ToString()
    {
        var key = GetKey();
        return $"{GetType().Name} [Key={(key != null ? key.ToString() : "null")}]";
    }
}

/// <summary>
///     Base class for entities with a strongly-typed key.
/// </summary>
/// <typeparam name="TKey">The type of the key.</typeparam>
public abstract class BonEntity<TKey> : BonEntity, IBonEntity<TKey>
{
    protected BonEntity() { }

    /// <summary>Creates an entity with an assigned identity.</summary>
    protected BonEntity(TKey id)
    {
        ArgumentNullException.ThrowIfNull(id);
        Id = id;
        if (BonEntityHelper.HasDefaultId(this))
            throw new ArgumentException("An assigned identity is required.", nameof(id));
    }

    /// <summary>
    ///     Gets or sets the identifier for the entity.
    /// </summary>
    public TKey Id { get; set; } = default!;

    /// <summary>
    ///     Gets the key that identifies the entity.
    /// </summary>
    /// <returns>The entity's key, or null for an unassigned identifier.</returns>
    public override object? GetKey()
    {
        return BonEntityHelper.HasDefaultId(this) ? null : Id;
    }
}
