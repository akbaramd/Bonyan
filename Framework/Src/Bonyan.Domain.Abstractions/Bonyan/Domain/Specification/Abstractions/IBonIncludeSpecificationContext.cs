using System.Linq.Expressions;

namespace Bonyan.Domain.Specification.Abstractions;

/// <summary>
/// A provider-neutral navigation include chain. Implementations retain the
/// owning query so nested includes update the specification's final query.
/// </summary>
public interface IBonIncludeSpecificationContext<TEntity, out TProperty> : IBonSpecificationContext<TEntity>
    where TEntity : class
{
    /// <summary>
    /// Appends a navigation to the current include chain. The previous navigation
    /// must be compatible with TPrevious or a collection of TPrevious.
    /// </summary>
    IBonIncludeSpecificationContext<TEntity, TNext> AppendInclude<TPrevious, TNext>(
        Expression<Func<TPrevious, TNext>> navigation);
}
