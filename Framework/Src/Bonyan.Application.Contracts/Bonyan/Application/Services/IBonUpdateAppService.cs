namespace Bonyan.Application.Services;

public interface IBonUpdateAppService<in TKey, in TCreateInput, TDto>
    : IBonApplicationService
{
    Task<ServiceResult<TDto>> UpdateAsync(TKey key, TCreateInput input, CancellationToken cancellationToken = default);
}

public interface IBonUpdateAppService<in TKey, TEntityDto>
    : IBonUpdateAppService<TKey, TEntityDto, TEntityDto>
{
}
