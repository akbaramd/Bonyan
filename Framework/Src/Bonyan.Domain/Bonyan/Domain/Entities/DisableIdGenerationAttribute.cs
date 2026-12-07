namespace Bonyan.Domain.Entities;

/// <summary>Prevents automatic identifier assignment for an entity or its identifier property.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Property, Inherited = true)]
public sealed class DisableIdGenerationAttribute : Attribute;
