using Bonyan.Domain.Enumerations;
using Bonyan.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Bonyan.EntityFrameworkCore.ValueObjects;

/// <summary>EF Core change tracking helpers for immutable domain values.</summary>
public static class BonValueComparers
{
    /// <summary>
    /// Creates a comparer using a shallow value-object snapshot. Supply a custom snapshot
    /// function if a derived type contains mutable reference members.
    /// </summary>
    public static ValueComparer<T> ForValueObject<T>() where T : BonValueObject
        => new((left, right) => left == right, value => value.GetHashCode(), value => (T)value.Clone());

    public static ValueComparer<T> ForEnumeration<T>() where T : BonEnumeration
        => new((left, right) => left == right, value => value.GetHashCode(), value => value);
}
