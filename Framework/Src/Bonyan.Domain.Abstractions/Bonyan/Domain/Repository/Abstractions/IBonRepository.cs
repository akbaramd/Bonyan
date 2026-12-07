using Bonyan.Domain.Entity;

namespace Bonyan.Domain.Repository.Abstractions;

/// <summary>Identifies a repository without exposing its persistence implementation.</summary>
public interface IBonRepository;

/// <summary>A repository with write operations and a strongly typed entity identifier.</summary>
public interface IBonRepository<TEntity, in TKey> : IBonRepository<TEntity>, IBonReadOnlyRepository<TEntity, TKey>
    where TEntity : class, IBonEntity<TKey>
{
    Task DeleteByIdAsync(TKey id, bool autoSave = false, CancellationToken cancellationToken = default);
}

/// <summary>Provides write operations for domain entities.</summary>
/// <remarks>autoSave flushes the current unit of work; it does not commit its transaction.</remarks>
public interface IBonRepository<TEntity> : IBonReadOnlyRepository<TEntity> where TEntity : class, IBonEntity
{
    Task<TEntity> AddAsync(TEntity entity, bool autoSave = false, CancellationToken cancellationToken = default);
    Task UpdateAsync(TEntity entity, bool autoSave = false, CancellationToken cancellationToken = default);
    Task DeleteAsync(TEntity entity, bool autoSave = false, CancellationToken cancellationToken = default);
    Task AddRangeAsync(IEnumerable<TEntity> entities, bool autoSave = false, CancellationToken cancellationToken = default);
    Task UpdateRangeAsync(IEnumerable<TEntity> entities, bool autoSave = false, CancellationToken cancellationToken = default);
    Task DeleteRangeAsync(IEnumerable<TEntity> entities, bool autoSave = false, CancellationToken cancellationToken = default);
}
