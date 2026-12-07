using System.Linq.Expressions;

namespace Bonyan.Domain.Specification.Abstractions;

/// <summary>Provider-neutral query composition. Execution belongs to the repository.</summary>
public interface IBonSpecificationContext<T> where T : class
{
    IQueryable<T> Query { get; }

    void AddCriteria(Expression<Func<T, bool>> criteria);
    void ApplyOrderBy<TKey>(Expression<Func<T, TKey>> keySelector);
    void ApplyOrderByDescending<TKey>(Expression<Func<T, TKey>> keySelector);
    void ApplyThenBy<TKey>(Expression<Func<T, TKey>> keySelector);
    void ApplyThenByDescending<TKey>(Expression<Func<T, TKey>> keySelector);
    IBonIncludeSpecificationContext<T, TProperty> AddInclude<TProperty>(Expression<Func<T, TProperty>> include);
    void ApplyWhereIn<TKey>(Expression<Func<T, TKey>> keySelector, IEnumerable<TKey> values);
    void ApplyDistinct();
}
