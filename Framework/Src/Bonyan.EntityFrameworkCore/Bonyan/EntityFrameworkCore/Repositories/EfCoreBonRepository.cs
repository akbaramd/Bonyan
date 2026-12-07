using Bonyan.Domain.Entities;
using Bonyan.Domain.Entity;
using Microsoft.EntityFrameworkCore;

namespace Bonyan.EntityFrameworkCore.Repositories;

/// <summary>Writes entities using the ambient EF Core unit of work.</summary>
public class EfCoreBonRepository<TEntity, TDbContext> : EfCoreReadonlyRepository<TEntity, TDbContext>, IEfCoreBonRepository<TEntity>
    where TEntity : class, IBonEntity
    where TDbContext : IEfDbContext
{
    public async Task<TEntity> AddAsync(TEntity entity, bool autoSave = false, CancellationToken cancellationToken = default)
        => await RepositoryWrites<TEntity>.AddAsync(await GetDbContextAsync(cancellationToken), entity, CurrentTenant?.Id, autoSave, cancellationToken);

    public async Task UpdateAsync(TEntity entity, bool autoSave = false, CancellationToken cancellationToken = default)
        => await RepositoryWrites<TEntity>.UpdateAsync(await GetDbContextAsync(cancellationToken), [entity], autoSave, cancellationToken);

    public async Task DeleteAsync(TEntity entity, bool autoSave = false, CancellationToken cancellationToken = default)
        => await RepositoryWrites<TEntity>.DeleteAsync(await GetDbContextAsync(cancellationToken), [entity], autoSave, cancellationToken);

    public async Task AddRangeAsync(IEnumerable<TEntity> entities, bool autoSave = false, CancellationToken cancellationToken = default)
        => await RepositoryWrites<TEntity>.AddRangeAsync(await GetDbContextAsync(cancellationToken), entities, CurrentTenant?.Id, autoSave, cancellationToken);

    public async Task UpdateRangeAsync(IEnumerable<TEntity> entities, bool autoSave = false, CancellationToken cancellationToken = default)
        => await RepositoryWrites<TEntity>.UpdateAsync(await GetDbContextAsync(cancellationToken), entities, autoSave, cancellationToken);

    public async Task DeleteRangeAsync(IEnumerable<TEntity> entities, bool autoSave = false, CancellationToken cancellationToken = default)
        => await RepositoryWrites<TEntity>.DeleteAsync(await GetDbContextAsync(cancellationToken), entities, autoSave, cancellationToken);
}

/// <summary>Writes entities with strongly typed identifiers using the ambient unit of work.</summary>
public class EfCoreBonRepository<TEntity, TKey, TDbContext> : EfCoreReadonlyRepository<TEntity, TKey, TDbContext>, IEfCoreBonRepository<TEntity, TKey>
    where TEntity : class, IBonEntity<TKey>
    where TDbContext : IEfDbContext
    where TKey : notnull
{
    public async Task DeleteByIdAsync(TKey id, bool autoSave = false, CancellationToken cancellationToken = default)
        => await DeleteAsync(await GetByIdAsync(id, cancellationToken), autoSave, cancellationToken);

    public async Task<TEntity> AddAsync(TEntity entity, bool autoSave = false, CancellationToken cancellationToken = default)
        => await RepositoryWrites<TEntity>.AddAsync(await GetDbContextAsync(cancellationToken), entity, CurrentTenant?.Id, autoSave, cancellationToken);

    public async Task UpdateAsync(TEntity entity, bool autoSave = false, CancellationToken cancellationToken = default)
        => await RepositoryWrites<TEntity>.UpdateAsync(await GetDbContextAsync(cancellationToken), [entity], autoSave, cancellationToken);

    public async Task DeleteAsync(TEntity entity, bool autoSave = false, CancellationToken cancellationToken = default)
        => await RepositoryWrites<TEntity>.DeleteAsync(await GetDbContextAsync(cancellationToken), [entity], autoSave, cancellationToken);

    public async Task AddRangeAsync(IEnumerable<TEntity> entities, bool autoSave = false, CancellationToken cancellationToken = default)
        => await RepositoryWrites<TEntity>.AddRangeAsync(await GetDbContextAsync(cancellationToken), entities, CurrentTenant?.Id, autoSave, cancellationToken);

    public async Task UpdateRangeAsync(IEnumerable<TEntity> entities, bool autoSave = false, CancellationToken cancellationToken = default)
        => await RepositoryWrites<TEntity>.UpdateAsync(await GetDbContextAsync(cancellationToken), entities, autoSave, cancellationToken);

    public async Task DeleteRangeAsync(IEnumerable<TEntity> entities, bool autoSave = false, CancellationToken cancellationToken = default)
        => await RepositoryWrites<TEntity>.DeleteAsync(await GetDbContextAsync(cancellationToken), entities, autoSave, cancellationToken);
}

/// <summary>Shared write semantics for keyed and unkeyed repositories.</summary>
internal static class RepositoryWrites<TEntity> where TEntity : class, IBonEntity
{
    public static async Task<TEntity> AddAsync(IEfDbContext context, TEntity entity, Guid? tenantId, bool autoSave, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        cancellationToken.ThrowIfCancellationRequested();
        BonEntityHelper.TrySetTenantId(entity, tenantId);
        var entry = await context.Set<TEntity>().AddAsync(entity, cancellationToken);
        await SaveAsync(context, autoSave, cancellationToken);
        return entry.Entity;
    }

    public static async Task AddRangeAsync(IEfDbContext context, IEnumerable<TEntity> entities, Guid? tenantId, bool autoSave, CancellationToken cancellationToken)
    {
        var snapshot = Snapshot(entities, cancellationToken);
        foreach (var entity in snapshot)
            BonEntityHelper.TrySetTenantId(entity, tenantId);

        await context.Set<TEntity>().AddRangeAsync(snapshot, cancellationToken);
        await SaveAsync(context, autoSave, cancellationToken);
    }

    public static Task UpdateAsync(IEfDbContext context, IEnumerable<TEntity> entities, bool autoSave, CancellationToken cancellationToken)
    {
        var snapshot = Snapshot(entities, cancellationToken);
        // EF tracks instances by key; entity equality is not a substitute for tracking state.
        // Let EF reject competing tracked instances rather than silently ignoring updates.
        foreach (var entity in snapshot)
        {
            if (context.Entry(entity).State == EntityState.Detached)
                context.Update(entity);
        }
        return SaveAsync(context, autoSave, cancellationToken);
    }

    public static Task DeleteAsync(IEfDbContext context, IEnumerable<TEntity> entities, bool autoSave, CancellationToken cancellationToken)
    {
        context.Set<TEntity>().RemoveRange(Snapshot(entities, cancellationToken));
        return SaveAsync(context, autoSave, cancellationToken);
    }

    private static TEntity[] Snapshot(IEnumerable<TEntity> entities, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entities);
        cancellationToken.ThrowIfCancellationRequested();
        var snapshot = entities.ToArray();
        if (snapshot.Any(entity => entity is null))
            throw new ArgumentException("An entity collection cannot contain null.", nameof(entities));
        cancellationToken.ThrowIfCancellationRequested();
        return snapshot;
    }

    private static async Task SaveAsync(IEfDbContext context, bool autoSave, CancellationToken cancellationToken)
    {
        if (autoSave)
            await context.SaveChangesAsync(cancellationToken);
    }
}
