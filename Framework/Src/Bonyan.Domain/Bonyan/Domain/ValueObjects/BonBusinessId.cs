using System.ComponentModel;

namespace Bonyan.Domain.ValueObjects;

/// <summary>An immutable, strongly typed domain identifier backed by a scalar value.</summary>
/// <remarks>
/// The public parameterless constructor of a concrete identifier exists for generic
/// factories and serializers. An identifier constructed without a value is unassigned.
/// </remarks>
[TypeConverter(typeof(BonBusinessIdTypeConverter))]
public abstract class BonBusinessId<T, TKey> : BonValueObject, IEquatable<BonBusinessId<T, TKey>>, IBonBusinessId
    where T : BonBusinessId<T, TKey>, new()
{
    protected BonBusinessId() { }

    protected BonBusinessId(TKey value) => Value = value;

    /// <summary>The assigned identifier. Initialization rejects null, default and blank keys.</summary>
    public TKey Value
    {
        get;
        init
        {
            if (!IsValid(value))
                throw new ArgumentException("The identifier cannot be null, default or blank.", nameof(value));
            field = value;
        }
    } = default!;

    bool IBonBusinessId.IsAssigned => IsValid(Value);

    private static bool IsValid(TKey value) =>
        value is not null && !EqualityComparer<TKey>.Default.Equals(value, default!) &&
        (value is not string text || !string.IsNullOrWhiteSpace(text));

    public static T FromValue(TKey value) => new() { Value = value };

    public static T NewId(TKey value) => FromValue(value);

    public bool Equals(BonBusinessId<T, TKey>? other) => base.Equals(other);

    public override bool Equals(object? obj) => base.Equals(obj);

    public override int GetHashCode() => base.GetHashCode();

    public static bool operator ==(BonBusinessId<T, TKey>? left, BonBusinessId<T, TKey>? right)
        => (BonValueObject?)left == right;

    public static bool operator !=(BonBusinessId<T, TKey>? left, BonBusinessId<T, TKey>? right)
        => !(left == right);

    public override string ToString() => Value?.ToString() ?? string.Empty;

    protected sealed override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }
}

internal interface IBonBusinessId
{
    bool IsAssigned { get; }
}

/// <summary>A strongly typed GUID identifier.</summary>
public abstract class BonBusinessId<T> : BonBusinessId<T, Guid> where T : BonBusinessId<T>, new()
{
    public BonBusinessId() { }

    public BonBusinessId(Guid value) : base(value) { }

    public static T NewId() => FromValue(Guid.NewGuid());

    public static T FromString(string value) => Parse(value, null);

    public static T Parse(string value, IFormatProvider? provider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (!Guid.TryParse(value, provider, out var parsed))
            throw new ArgumentException("Invalid GUID format.", nameof(value));
        return FromValue(parsed);
    }

    public static bool TryParse(string? value, out T? result)
    {
        result = Guid.TryParse(value, out var parsed) && parsed != Guid.Empty ? FromValue(parsed) : null;
        return result is not null;
    }
}
