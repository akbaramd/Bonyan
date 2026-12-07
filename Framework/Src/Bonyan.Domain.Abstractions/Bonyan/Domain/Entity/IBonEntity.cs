namespace Bonyan.Domain.Entity;

/// <summary>Identifies a domain entity by its identity rather than its mutable state.</summary>
public interface IBonEntity
{
    /// <summary>Returns the entity key, or null when no identifier has been assigned.</summary>
    object? GetKey();
}

public interface IBonEntity<TKey> : IBonEntity
{
    /// <summary>The identity, assignable for construction and persistence materialization.</summary>
    TKey Id { get; set; }
}
