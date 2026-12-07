using Bonyan.Application.Dto;
using Bonyan.Domain.Repository.Abstractions;

namespace Bonyan.Application.Services;



public interface
    IBonReadonlyAppService<in TKey, in TFilterDto, TDto> : IBonReadonlyAppService<TKey, TFilterDto, TDto
    , TDto>
    where TDto : class
    where TFilterDto : IBonPaginateDto
{
}

public interface IBonReadonlyAppService<in TKey, in TFilterDto, TDto, TDetailDto> : IBonApplicationService
    where TDto : class
    where TDetailDto : class
    where TFilterDto : IBonPaginateDto
{
    Task<ServiceResult<TDetailDto>> DetailAsync(TKey key, CancellationToken cancellationToken = default);
    Task<ServiceResult<BonPaginatedResult<TDto>>> PaginatedAsync(TFilterDto paginateDto, CancellationToken cancellationToken = default);
}
