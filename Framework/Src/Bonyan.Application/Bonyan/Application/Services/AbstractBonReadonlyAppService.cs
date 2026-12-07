using Bonyan.UnitOfWork;
using Bonyan.Application.Dto;
using Bonyan.Domain.Entity;
using Bonyan.Domain.Repository.Abstractions;

namespace Bonyan.Application.Services;

/// <summary>Coordinates read use cases without executing provider-specific queries or embedding domain rules.</summary>
public abstract class AbstractBonReadonlyAppService<TEntity, TKey, TFilterDto, TDto, TDetailDto>
    : BonApplicationService, IBonReadonlyAppService<TKey, TFilterDto, TDto, TDetailDto>
    where TEntity : class, IBonEntity<TKey>
    where TDto : class
    where TDetailDto : class
    where TFilterDto : IBonPaginateDto
{
    protected virtual IBonReadOnlyRepository<TEntity, TKey> Repository =>
        LazyServiceProvider.LazyGetRequiredService<IBonReadOnlyRepository<TEntity, TKey>>();

    [BonUnitOfWork(false)]
    public virtual async Task<ServiceResult<TDetailDto>> DetailAsync(TKey key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        cancellationToken.ThrowIfCancellationRequested();
        var entity = await GetEntityByIdAsync(key, cancellationToken);
        return entity is null
            ? ServiceResult<TDetailDto>.Failure("Entity not found.", "NotFound")
            : ServiceResult<TDetailDto>.Success(MapToDetailDto(entity));
    }

    [BonUnitOfWork(false)]
    public virtual async Task<ServiceResult<BonPaginatedResult<TDto>>> PaginatedAsync(
        TFilterDto paginateDto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paginateDto);
        ArgumentOutOfRangeException.ThrowIfNegative(paginateDto.Skip);
        ArgumentOutOfRangeException.ThrowIfNegative(paginateDto.Take);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(paginateDto.Take, BonPaginateDto.MaxPageSize);
        cancellationToken.ThrowIfCancellationRequested();
        var page = await Repository.PaginatedAsync(
            query => ApplyFiltering(query, paginateDto),
            query => ApplyPagination(ApplySorting(query, paginateDto), paginateDto),
            paginateDto.Skip, paginateDto.Take, cancellationToken);
        return ServiceResult<BonPaginatedResult<TDto>>.Success(
            new(page.Results.Select(MapToDto), page.Skip, page.Take, page.TotalCount));
    }

    protected virtual Task<TEntity?> GetEntityByIdAsync(TKey id, CancellationToken cancellationToken = default)
        => Repository.FindByIdAsync(id, cancellationToken);

    protected virtual IQueryable<TEntity> ApplyFiltering(IQueryable<TEntity> query, TFilterDto input) => query;

    /// <summary>Provides stable ordering before paging. Override for a business-specific sort.</summary>
    protected virtual IQueryable<TEntity> ApplySorting(IQueryable<TEntity> query, TFilterDto input)
        => query.OrderBy(entity => entity.Id);

    protected virtual IQueryable<TEntity> ApplyPagination(IQueryable<TEntity> query, TFilterDto input)
        => query.Skip(input.Skip).Take(input.Take);

    protected virtual TDto MapToDto(TEntity entity) => Mapper.Map<TEntity, TDto>(entity);
    protected virtual TDetailDto MapToDetailDto(TEntity entity) => Mapper.Map<TEntity, TDetailDto>(entity);
}
