using System.Linq.Expressions;

namespace Bonyan.Domain.Specification.Abstractions;

/// <summary>Strongly typed, persistence-independent navigation chaining.</summary>
public static class IncludeSpecificationContextExtensions
{
    public static IBonIncludeSpecificationContext<TEntity, TNext> ThenInclude<TEntity, TPrevious, TNext>(
        this IBonIncludeSpecificationContext<TEntity, TPrevious> context,
        Expression<Func<TPrevious, TNext>> navigation) where TEntity : class
        => context.AppendInclude(navigation);

    public static IBonIncludeSpecificationContext<TEntity, TNext> ThenInclude<TEntity, TPrevious, TNext>(
        this IBonIncludeSpecificationContext<TEntity, IEnumerable<TPrevious>> context,
        Expression<Func<TPrevious, TNext>> navigation) where TEntity : class
        => context.AppendInclude(navigation);

    public static IBonIncludeSpecificationContext<TEntity, TNext> ThenInclude<TEntity, TPrevious, TNext>(
        this IBonIncludeSpecificationContext<TEntity, ICollection<TPrevious>> context,
        Expression<Func<TPrevious, TNext>> navigation) where TEntity : class
        => context.AppendInclude(navigation);
}
