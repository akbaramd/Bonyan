using System.Linq.Expressions;

namespace Microsoft.EntityFrameworkCore;

/// <summary>Optional navigation loading for EF-backed queries.</summary>
public static class QueryableIncludeExtensions
{
    /// <summary>Applies Include; non-EF providers retain their original query.</summary>
    public static IQueryable<TEntity> IncludeIfAvailable<TEntity>(
        this IQueryable<TEntity> query, Expression<Func<TEntity, object>> navigation) where TEntity : class
        => query.Include(navigation);
}
