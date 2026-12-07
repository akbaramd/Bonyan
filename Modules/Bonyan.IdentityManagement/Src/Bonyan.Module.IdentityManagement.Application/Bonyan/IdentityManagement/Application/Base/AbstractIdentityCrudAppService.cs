using Bonyan.Application.Dto;
using Bonyan.Application.Services;
using Bonyan.Domain.Entity;
using Bonyan.Domain.Repository.Abstractions;

namespace Bonyan.IdentityManagement.Application.Base;

/// <summary>Reuses generic read use cases; identity writes must use domain managers.</summary>
public abstract class AbstractIdentityCrudAppService<TEntity, TKey, TFilterDto, TGetOutputDto, TCreateInput, TUpdateInput>
    : AbstractBonReadonlyAppService<TEntity, TKey, TFilterDto, TGetOutputDto, TGetOutputDto>,
        IBonCrudAppService<TKey, TFilterDto, TCreateInput, TUpdateInput, TGetOutputDto>
    where TEntity : class, IBonEntity<TKey>
    where TFilterDto : IBonPaginateDto
    where TGetOutputDto : class
    where TCreateInput : class
    where TUpdateInput : class
{
    protected IBonReadOnlyRepository<TEntity, TKey> ReadOnlyRepository => Repository;

    public abstract Task<ServiceResult<TGetOutputDto>> CreateAsync(TCreateInput input, CancellationToken cancellationToken = default);
    public abstract Task<ServiceResult<TGetOutputDto>> UpdateAsync(TKey id, TUpdateInput input, CancellationToken cancellationToken = default);
    public abstract Task<ServiceResult> DeleteAsync(TKey id, CancellationToken cancellationToken = default);
}
