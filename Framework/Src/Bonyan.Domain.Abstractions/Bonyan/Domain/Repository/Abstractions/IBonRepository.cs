using Bonyan.Domain.Entity;

namespace Bonyan.Domain.Repository.Abstractions;

/// <summary>Identifies a repository without exposing its persistence implementation.</summary>
public interface IBonRepository;

/// <summary>A repository with write operations and a strongly typed entity identifier.</summary>
public interface IBonRepository<TEntity, in TKey> : IBonRepository<TEntity>, IBonReadOnlyRepository<TEntity, TKey>
    where TEntity : class, IBonEntity<TKey>
{
    Task DeleteByIdAsync(TKey id, bool autoSave = false);
}

/// <summary>Provides write operations for domain entities.</summary>
public interface IBonRepository<TEntity> : IBonReadOnlyRepository<TEntity> where TEntity : class, IBonEntity
{
    Task<TEntity> AddAsync(TEntity entity, bool autoSave = false);
    Task UpdateAsync(TEntity entity, bool autoSave = false);
    Task DeleteAsync(TEntity entity, bool autoSave = false);
    Task AddRangeAsync(IEnumerable<TEntity> entities, bool autoSave = false);
    Task UpdateRangeAsync(IEnumerable<TEntity> entities, bool autoSave = false);
    Task DeleteRangeAsync(IEnumerable<TEntity> entities, bool autoSave = false);
}
