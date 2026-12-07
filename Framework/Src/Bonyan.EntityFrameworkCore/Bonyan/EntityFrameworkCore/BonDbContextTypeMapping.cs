namespace Bonyan.EntityFrameworkCore;

/// <summary>Identifies aliases registered by the framework for the same concrete context.</summary>
internal sealed record BonDbContextTypeMapping(Type Alias, Type ContextType);
