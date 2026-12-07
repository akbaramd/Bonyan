namespace Bonyan.Domain.Entities;

/// <summary>
///     Represents a named reference or definition entity with a strongly typed key.
/// </summary>
/// <typeparam name="TKey">The type of the key.</typeparam>
public abstract class BonDefinitionEntity<TKey> : BonEntity<TKey>
{
    public string Name { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
}
