using System.Linq.Expressions;
using Bonyan.DependencyInjection.ServiceProvider;
using Bonyan.Domain.Entities;
using Bonyan.Domain.Entity;
using Bonyan.Domain.Repository.Abstractions;
using Bonyan.Domain.Specification.Abstractions;
using Bonyan.EntityFrameworkCore.Specifications;
using Bonyan.MultiTenant;
using Bonyan.UnitOfWork;
using Microsoft.EntityFrameworkCore;

namespace Bonyan.EntityFrameworkCore.Repositories;

/// <summary>Executes repository queries using the current EF Core context and unit of work.</summary>
public abstract class EfCoreReadonlyRepository<TEntity, TDbContext> : IReadonlyEfCoreRepository<TEntity>, IBonUnitOfWorkEnabled, IEfCoreRepositoryTracking
    where TEntity : class, IBonEntity
    where TDbContext : IEfDbContext
{
    public IBonLazyServiceProvider LazyServiceProvider { get; set; } = default!;
    public IBonDbContextProvider<TDbContext> BonDbContextProvider =>
        LazyServiceProvider.LazyGetRequiredService<IBonDbContextProvider<TDbContext>>();
    public IBonCurrentTenant? CurrentTenant => LazyServiceProvider.LazyGetService<IBonCurrentTenant>();
    public bool? IsChangeTrackingEnabled { get; set; } = true;

    protected virtual IQueryable<TEntity> PrepareQuery(DbSet<TEntity> dbSet) => dbSet;

    internal async Task<IQueryable<TEntity>> GetQueryAsync(CancellationToken cancellationToken = default)
    {
        var dbContext = await GetDbContextAsync(cancellationToken);
        var query = PrepareQuery(dbContext.Set<TEntity>());
        return IsChangeTrackingEnabled == false ? query.AsNoTracking() : query;
    }

    public Task<TDbContext> GetDbContextAsync() => GetDbContextAsync(CancellationToken.None);

    protected async Task<TDbContext> GetDbContextAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var context = await BonDbContextProvider.GetDbContextAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return context;
    }

    public Task<IQueryable<TEntity>> GetQueryableAsync(CancellationToken cancellationToken = default)
        => GetQueryAsync(cancellationToken);

    public async Task<IEnumerable<TEntity>> FindAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
        => await (await GetQueryAsync(cancellationToken)).Where(predicate).ToListAsync(cancellationToken);

    public async Task<TEntity?> FindOneAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
        => await (await GetQueryAsync(cancellationToken)).FirstOrDefaultAsync(predicate, cancellationToken);

    public async Task<int> CountAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
        => await (await GetQueryAsync(cancellationToken)).CountAsync(predicate, cancellationToken);

    public async Task<bool> ExistsAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
        => await (await GetQueryAsync(cancellationToken)).AnyAsync(predicate, cancellationToken);

    public async Task<IEnumerable<TEntity>> FindAsync(IBonSpecification<TEntity> bonSpecification, CancellationToken cancellationToken = default)
        => await ApplySpecification(await GetQueryAsync(cancellationToken), bonSpecification).ToListAsync(cancellationToken);

    public async Task<int> CountAsync(IBonSpecification<TEntity> specification, CancellationToken cancellationToken = default)
        => await ApplySpecification(await GetQueryAsync(cancellationToken), specification).CountAsync(cancellationToken);

    public async Task<bool> ExistsAsync(IBonSpecification<TEntity> specification, CancellationToken cancellationToken = default)
        => await ApplySpecification(await GetQueryAsync(cancellationToken), specification).AnyAsync(cancellationToken);

    public async Task<TEntity?> FindOneAsync(IBonSpecification<TEntity> bonSpecification, CancellationToken cancellationToken = default)
        => await ApplySpecification(await GetQueryAsync(cancellationToken), bonSpecification).FirstOrDefaultAsync(cancellationToken);

    public async Task<TEntity> GetOneAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
        => await FindOneAsync(predicate, cancellationToken)
           ?? throw new KeyNotFoundException($"No {typeof(TEntity).Name} matched the predicate.");

    public async Task<TEntity> GetOneAsync(IBonSpecification<TEntity> bonSpecification, CancellationToken cancellationToken = default)
        => await FindOneAsync(bonSpecification, cancellationToken)
           ?? throw new KeyNotFoundException($"No {typeof(TEntity).Name} matched the specification.");

    public Task<BonPaginatedResult<TEntity>> PaginatedAsync(BonPaginatedSpecification<TEntity> paginateSpecification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paginateSpecification);
        return paginateSpecification is BonPaginatedAndSortableSpecification<TEntity> sorted
            ? PaginatedAsync(sorted, cancellationToken)
            : PaginatedAsync(query => ApplySpecification(query, paginateSpecification),
                query => query.Skip(paginateSpecification.Skip).Take(paginateSpecification.Take),
                paginateSpecification.Skip, paginateSpecification.Take, cancellationToken);
    }

    public Task<BonPaginatedResult<TEntity>> PaginatedAsync(BonPaginatedAndSortableSpecification<TEntity> paginateSpecification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paginateSpecification);
        return PaginatedAsync(query => ApplySpecification(query, paginateSpecification),
            query => ApplySort(query, paginateSpecification.SortBy, paginateSpecification.SortDirection)
                .Skip(paginateSpecification.Skip).Take(paginateSpecification.Take),
            paginateSpecification.Skip, paginateSpecification.Take, cancellationToken);
    }

    public Task<BonPaginatedResult<TEntity>> PaginatedAsync(Expression<Func<TEntity, bool>> predicate, int take, int skip,
        CancellationToken cancellationToken = default)
        => PaginatedAsync(query => query.Where(predicate), query => query.Skip(skip).Take(take), skip, take, cancellationToken);

    public async Task<BonPaginatedResult<TEntity>> PaginatedAsync(
        Func<IQueryable<TEntity>, IQueryable<TEntity>> filter,
        Func<IQueryable<TEntity>, IQueryable<TEntity>> paginate,
        int skip, int take, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(paginate);
        ArgumentOutOfRangeException.ThrowIfNegative(skip);
        ArgumentOutOfRangeException.ThrowIfNegative(take);

        var query = filter(await GetQueryAsync(cancellationToken));
        var pagedQuery = paginate(query);
        var count = await query.CountAsync(cancellationToken);
        var items = count == 0 || take == 0 || skip >= count
            ? []
            : await pagedQuery.ToListAsync(cancellationToken);
        return new(items, skip, take, count);
    }

    private static IQueryable<TEntity> ApplySpecification(IQueryable<TEntity> query, IBonSpecification<TEntity> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);
        var context = new EfCoreSpecificationContext<TEntity>(query);
        specification.Handle(context);
        return context.Query;
    }

    private static IQueryable<TEntity> ApplySort(IQueryable<TEntity> query, string path, string direction)
    {
        var parameter = Expression.Parameter(typeof(TEntity), "entity");
        Expression body = parameter;
        foreach (var name in path.Split('.'))
        {
            var property = body.Type.GetProperty(name);
            if (property?.GetMethod is not { IsPublic: true, IsStatic: false } ||
                property.GetIndexParameters().Length != 0)
                throw new ArgumentException($"Unknown sort property '{path}'.", nameof(path));
            body = Expression.Property(body, property);
        }

        var selector = Expression.Lambda(body, parameter);
        var method = direction == "desc" ? nameof(Queryable.OrderByDescending) : nameof(Queryable.OrderBy);
        var call = Expression.Call(typeof(Queryable), method, [typeof(TEntity), body.Type],
            query.Expression, Expression.Quote(selector));
        return query.Provider.CreateQuery<TEntity>(call);
    }
}

/// <summary>Read-only repository with a strongly typed entity identifier.</summary>
public class EfCoreReadonlyRepository<TEntity, TKey, TDbContext> : EfCoreReadonlyRepository<TEntity, TDbContext>, IReadonlyEfCoreRepository<TEntity, TKey>
    where TEntity : class, IBonEntity<TKey>
    where TDbContext : IEfDbContext
    where TKey : notnull
{
    public async Task<TEntity> GetByIdAsync(TKey id, CancellationToken cancellationToken = default)
        => await FindByIdAsync(id, cancellationToken)
           ?? throw new KeyNotFoundException($"{typeof(TEntity).Name} was not found.");

    public Task<TEntity?> FindByIdAsync(TKey id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);
        return FindOneAsync(BonEntityHelper.CreateEqualityExpressionForId<TEntity, TKey>(id), cancellationToken);
    }

    public Task<IEnumerable<TEntity>> GetByPredicateAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
        => FindAsync(predicate, cancellationToken);
}
