using System.Linq.Expressions;
using Bonyan.Domain.Specification.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace Bonyan.EntityFrameworkCore.Specifications;

/// <summary>Applies a domain specification to an EF Core query without exposing EF types in domain contracts.</summary>
public class EfCoreSpecificationContext<TEntity> : IBonSpecificationContext<TEntity> where TEntity : class
{
    private readonly EfCoreSpecificationContext<TEntity>? _owner;
    private IQueryable<TEntity> _query;

    public EfCoreSpecificationContext(IQueryable<TEntity> query)
        => _query = query ?? throw new ArgumentNullException(nameof(query));

    private EfCoreSpecificationContext(EfCoreSpecificationContext<TEntity> owner)
    {
        _owner = owner;
        _query = owner.Query;
    }

    public IQueryable<TEntity> Query
    {
        get => _owner?.Query ?? _query;
        private set
        {
            if (_owner is null) _query = value;
            else _owner.Query = value;
        }
    }

    public void AddCriteria(Expression<Func<TEntity, bool>> criteria) => Query = Query.Where(criteria);
    public void ApplyOrderBy<TKey>(Expression<Func<TEntity, TKey>> keySelector) => Query = Query.OrderBy(keySelector);
    public void ApplyOrderByDescending<TKey>(Expression<Func<TEntity, TKey>> keySelector) => Query = Query.OrderByDescending(keySelector);

    public void ApplyThenBy<TKey>(Expression<Func<TEntity, TKey>> keySelector)
        => Query = GetOrderedQuery().ThenBy(keySelector);

    public void ApplyThenByDescending<TKey>(Expression<Func<TEntity, TKey>> keySelector)
        => Query = GetOrderedQuery().ThenByDescending(keySelector);

    private IOrderedQueryable<TEntity> GetOrderedQuery()
        => Query.Expression is MethodCallExpression call &&
           call.Method.DeclaringType == typeof(Queryable) &&
           call.Method.Name is nameof(Queryable.OrderBy) or nameof(Queryable.OrderByDescending) or
               nameof(Queryable.ThenBy) or nameof(Queryable.ThenByDescending) &&
           Query is IOrderedQueryable<TEntity> ordered
            ? ordered
            : throw new InvalidOperationException("Apply an initial ordering before ThenBy.");

    public IBonIncludeSpecificationContext<TEntity, TProperty> AddInclude<TProperty>(
        Expression<Func<TEntity, TProperty>> include)
    {
        var query = Query.Include(include);
        Query = query;
        return new IncludeContext<TProperty>(this, query);
    }

    public void ApplyWhereIn<TKey>(Expression<Func<TEntity, TKey>> keySelector, IEnumerable<TKey> values)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        ArgumentNullException.ThrowIfNull(values);
        // Keep the selector in the expression tree. Compiling it would prevent
        // relational providers from translating the predicate into SQL.
        var snapshot = values.ToArray();
        Expression<Func<TKey, bool>> contains = key => snapshot.Contains(key);
        var body = new ReplaceParameterVisitor(contains.Parameters[0], keySelector.Body).Visit(contains.Body)!;
        AddCriteria(Expression.Lambda<Func<TEntity, bool>>(body, keySelector.Parameters));
    }

    public void ApplyDistinct() => Query = Query.Distinct();

    private sealed class IncludeContext<TProperty>(
        EfCoreSpecificationContext<TEntity> owner,
        IIncludableQueryable<TEntity, TProperty> included)
        : EfCoreSpecificationContext<TEntity>(owner), IBonIncludeSpecificationContext<TEntity, TProperty>
    {
        public IBonIncludeSpecificationContext<TEntity, TNext> AppendInclude<TPrevious, TNext>(
            Expression<Func<TPrevious, TNext>> navigation)
        {
            ArgumentNullException.ThrowIfNull(navigation);
            // Chaining a stale Include would overwrite subsequent filters or includes.
            if (!ReferenceEquals(Query, included))
                throw new InvalidOperationException("Complete ThenInclude chaining before modifying the specification query.");

            IIncludableQueryable<TEntity, TNext> next = included switch
            {
                IIncludableQueryable<TEntity, IEnumerable<TPrevious>> collection => collection.ThenInclude(navigation),
                IIncludableQueryable<TEntity, TPrevious> reference => reference.ThenInclude(navigation),
                _ => throw new InvalidOperationException("The previous navigation type is incompatible with the include chain.")
            };
            Query = next;
            return new IncludeContext<TNext>(this, next);
        }
    }

    private sealed class ReplaceParameterVisitor(ParameterExpression parameter, Expression replacement) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
            => node == parameter ? replacement : base.VisitParameter(node);
    }
}
