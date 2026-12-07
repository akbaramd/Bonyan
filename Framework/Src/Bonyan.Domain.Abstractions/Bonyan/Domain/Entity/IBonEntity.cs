namespace Bonyan.Domain.Entity;

public interface IBonEntity
{
    /// <summary>Returns the entity key, or null when no identifier has been assigned.</summary>
    object? GetKey();
}

public interface IBonEntity<TKey> : IBonEntity
{
    public TKey Id { get; set; }
}
