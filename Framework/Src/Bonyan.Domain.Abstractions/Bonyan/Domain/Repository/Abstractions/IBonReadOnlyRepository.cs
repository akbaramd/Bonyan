using System.Linq.Expressions;
using Bonyan.Domain.Entity;
using Bonyan.Domain.Specification.Abstractions;

namespace Bonyan.Domain.Repository.Abstractions;

/// <summary>Reads domain entities without exposing a concrete persistence provider.</summary>
public interface IBonReadOnlyRepository<TEntity> : IBonRepository where TEntity : class, IBonEntity
{
    /// <summary>Returns a deferred query bound to the current repository scope. Prefer materialized operations.</summary>
    Task<IQueryable<TEntity>> GetQueryableAsync(CancellationToken cancellationToken = default);
    Task<IEnumerable<TEntity>> FindAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
    /// <summary>Returns the first matching entity, or null if none exists.</summary>
    Task<TEntity?> FindOneAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
    /// <summary>Returns the first matching entity, or throws KeyNotFoundException.</summary>
    Task<TEntity> GetOneAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
    Task<IEnumerable<TEntity>> FindAsync(IBonSpecification<TEntity> bonSpecification, CancellationToken cancellationToken = default);
    Task<TEntity?> FindOneAsync(IBonSpecification<TEntity> bonSpecification, CancellationToken cancellationToken = default);
    Task<TEntity> GetOneAsync(IBonSpecification<TEntity> bonSpecification, CancellationToken cancellationToken = default);
    Task<int> CountAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
    Task<int> CountAsync(IBonSpecification<TEntity> specification, CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(IBonSpecification<TEntity> specification, CancellationToken cancellationToken = default);
    
    Task<BonPaginatedResult<TEntity>> PaginatedAsync(BonPaginatedSpecification<TEntity> paginateSpecification, CancellationToken cancellationToken = default);
    Task<BonPaginatedResult<TEntity>> PaginatedAsync(BonPaginatedAndSortableSpecification<TEntity> paginateSpecification, CancellationToken cancellationToken = default);
    Task<BonPaginatedResult<TEntity>> PaginatedAsync(Expression<Func<TEntity, bool>> predicate, int take, int skip, CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts the filtered query and materializes its requested page using the
    /// repository's provider. Query transformations must not execute the query.
    /// </summary>
    Task<BonPaginatedResult<TEntity>> PaginatedAsync(
        Func<IQueryable<TEntity>, IQueryable<TEntity>> filter,
        Func<IQueryable<TEntity>, IQueryable<TEntity>> paginate,
        int skip, int take, CancellationToken cancellationToken = default);
}

/// <summary>Reads entities with a strongly typed identifier.</summary>
public interface IBonReadOnlyRepository<TEntity, in TKey> : IBonReadOnlyRepository<TEntity>
    where TEntity : class, IBonEntity<TKey>
{
    /// <summary>Returns null when the entity is missing.</summary>
    Task<TEntity?> FindByIdAsync(TKey id, CancellationToken cancellationToken = default);
    /// <summary>Throws KeyNotFoundException when the entity is missing.</summary>
    Task<TEntity> GetByIdAsync(TKey id, CancellationToken cancellationToken = default);
    Task<IEnumerable<TEntity>> GetByPredicateAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
}
