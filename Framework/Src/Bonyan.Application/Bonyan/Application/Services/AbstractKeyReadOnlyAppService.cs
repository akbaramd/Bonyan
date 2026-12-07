using Bonyan.Application.Dto;
using Bonyan.Domain.Entity;
using Bonyan.Domain.Repository.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.Application.Services;

public abstract class AbstractBonReadonlyAppService<TEntity, TKey, TFilterDto, TDto, TDetailDto>
    : BonApplicationService, IBonReadonlyAppService<TKey, TFilterDto, TDto, TDetailDto>
    where TEntity : class, IBonEntity<TKey>
    where TDto : class
    where TDetailDto : class
    where TFilterDto : IBonPaginateDto
{
    protected IBonReadOnlyRepository<TEntity, TKey> Repository =>
        LazyServiceProvider.LazyGetRequiredService<IBonReadOnlyRepository<TEntity, TKey>>();

    protected AbstractBonReadonlyAppService()
    {
     
    }

    public virtual async Task<ServiceResult<TDetailDto>> DetailAsync(TKey key)
    {
        var entity = await GetEntityByIdAsync(key);
        var dto = MapToDetailDto(entity);
        return ServiceResult<TDetailDto>.Success(dto);
    }

    public virtual async Task<ServiceResult<BonPaginatedResult<TDto>>> PaginatedAsync(TFilterDto paginateDto)
    {
        var page = await Repository.PaginatedAsync(
            query => ApplyFiltering(query, paginateDto),
            query => ApplyPagination(query, paginateDto),
            paginateDto.Skip, paginateDto.Take);
        var result = new BonPaginatedResult<TDto>(
            page.Results.Select(MapToDto).ToArray(), page.Skip, page.Take, page.TotalCount);
        return ServiceResult<BonPaginatedResult<TDto>>.Success(result);
    }

    protected abstract Task<TEntity?> GetEntityByIdAsync(TKey id);

    protected virtual IQueryable<TEntity> ApplyFiltering(IQueryable<TEntity> query, TFilterDto input)
    {
        return query;
    }

    protected virtual IQueryable<TEntity> ApplyPagination(IQueryable<TEntity> query, TFilterDto input)
    {
        return query.Skip(input.Skip).Take(input.Take);
    }


    protected virtual TDto MapToDto(TEntity entity)
    {
        return Mapper.Map<TEntity, TDto>(entity);
    }

    protected virtual TDetailDto MapToDetailDto(TEntity entity)
    {
        return Mapper.Map<TEntity, TDetailDto>(entity);
    }
}
