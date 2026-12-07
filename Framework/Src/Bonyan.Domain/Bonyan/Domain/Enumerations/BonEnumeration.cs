using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Bonyan.Domain.ValueObjects;

namespace Bonyan.Domain.Enumerations;

/// <summary>
/// An immutable enumeration value with a stable numeric identity and a display name.
/// Equality and ordering use the identity within the same concrete enumeration type.
/// </summary>
/// <remarks>
/// Declare catalog values as public static readonly fields on the concrete type.
/// The catalog is validated and snapshotted on first lookup.
/// </remarks>
public abstract class BonEnumeration : BonValueObject, IComparable, IComparable<BonEnumeration>
{
    protected BonEnumeration(int id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Id = id;
        Name = name;
    }

    public int Id { get; }
    public string Name { get; }

    public int CompareTo(BonEnumeration? other)
    {
        if (other is null) return 1;
        if (GetType() != other.GetType())
            throw new ArgumentException("Only values of the same enumeration type can be compared.", nameof(other));
        return Id.CompareTo(other.Id);
    }

    public int CompareTo(object? other) => other switch
    {
        null => 1,
        BonEnumeration enumeration => CompareTo(enumeration),
        _ => throw new ArgumentException("The value must be an enumeration.", nameof(other))
    };

    protected sealed override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Id;
    }

    public override string ToString() => Name;
    public override bool Equals(object? obj) => base.Equals(obj);
    public override int GetHashCode() => base.GetHashCode();

    public static implicit operator int(BonEnumeration enumeration) => enumeration.Id;
    public static implicit operator string(BonEnumeration enumeration) => enumeration.Name;

    public static bool operator ==(BonEnumeration? left, BonEnumeration? right) => (BonValueObject?)left == right;
    public static bool operator !=(BonEnumeration? left, BonEnumeration? right) => !(left == right);
    public static bool operator <(BonEnumeration left, BonEnumeration right) => Compare(left, right) < 0;
    public static bool operator >(BonEnumeration left, BonEnumeration right) => Compare(left, right) > 0;
    public static bool operator <=(BonEnumeration left, BonEnumeration right) => Compare(left, right) <= 0;
    public static bool operator >=(BonEnumeration left, BonEnumeration right) => Compare(left, right) >= 0;

    private static int Compare(BonEnumeration left, BonEnumeration right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return left.CompareTo(right);
    }

    /// <summary>Returns the validated, read-only catalog in declaration order.</summary>
    public static IEnumerable<T> GetAll<T>() where T : BonEnumeration => Catalog<T>.Values;

    public static T? FromId<T>(int id) where T : BonEnumeration => Catalog<T>.ById.GetValueOrDefault(id);

    public static T? FromName<T>(string name) where T : BonEnumeration
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return Catalog<T>.ByName.GetValueOrDefault(name);
    }

    public static bool TryParse<T>(int id, [NotNullWhen(true)] out T? result) where T : BonEnumeration
        => Catalog<T>.ById.TryGetValue(id, out result);

    public static bool TryParse<T>(string? name, [NotNullWhen(true)] out T? result) where T : BonEnumeration
    {
        result = string.IsNullOrWhiteSpace(name) ? null : FromName<T>(name);
        return result is not null;
    }

    public static IEnumerable<string> GetNames<T>() where T : BonEnumeration => GetAll<T>().Select(value => value.Name);
    public static IEnumerable<int> GetIds<T>() where T : BonEnumeration => GetAll<T>().Select(value => value.Id);

    public static T? GetByIdOrDefault<T>(int id) where T : BonEnumeration => FromId<T>(id);

    public static T GetByIdOrThrow<T>(int id) where T : BonEnumeration
        => FromId<T>(id) ?? throw new InvalidOperationException($"Unknown {typeof(T).Name} identity {id}.");

    public static T? GetByNameOrDefault<T>(string name) where T : BonEnumeration => FromName<T>(name);

    public static T GetByNameOrThrow<T>(string name) where T : BonEnumeration
        => FromName<T>(name) ?? throw new InvalidOperationException($"Unknown {typeof(T).Name} name '{name}'.");

    public static IEnumerable<(int Id, string Name)> GetIdNamePairs<T>() where T : BonEnumeration
        => GetAll<T>().Select(value => (value.Id, value.Name));

    private static class Catalog<T> where T : BonEnumeration
    {
        public static readonly IReadOnlyList<T> Values;
        public static readonly FrozenDictionary<int, T> ById;
        public static readonly FrozenDictionary<string, T> ByName;

        static Catalog()
        {
            var fields = typeof(T).GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
            var ids = new Dictionary<int, T>();
            var names = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
            var values = new List<T>();

            foreach (var field in fields.Where(field => typeof(T).IsAssignableFrom(field.FieldType)))
            {
                if (field.GetValue(null) is not T value)
                    throw new InvalidOperationException($"Enumeration field {typeof(T).Name}.{field.Name} has no value.");

                // A second field referring to the same constant is an alias, not a duplicate value.
                if (ids.TryGetValue(value.Id, out var existing) && ReferenceEquals(existing, value))
                    continue;

                if (!ids.TryAdd(value.Id, value) || !names.TryAdd(value.Name, value))
                    throw new InvalidOperationException($"Duplicate identity or name in enumeration {typeof(T).Name}.");

                values.Add(value);
            }

            Values = values.AsReadOnly();
            ById = ids.ToFrozenDictionary();
            ByName = names.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        }
    }
}
