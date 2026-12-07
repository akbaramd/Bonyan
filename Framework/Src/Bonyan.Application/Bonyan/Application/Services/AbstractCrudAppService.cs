using Bonyan.MultiTenant;
using Bonyan.Application.Dto;
using Bonyan.Domain.Entity;
using Bonyan.Domain.Repository.Abstractions;

namespace Bonyan.Application.Services;

/// <summary>
/// Coordinates generic CRUD use cases. Override mapping or use dedicated domain services when
/// an aggregate requires business-specific creation or update behavior.
/// </summary>
public abstract class AbstractCrudAppService<TEntity, TKey, TPaginateDto, TGetOutputDto, TGetListOutputDto,
    TCreateInput, TUpdateInput>
    : AbstractBonReadonlyAppService<TEntity, TKey, TPaginateDto, TGetListOutputDto, TGetOutputDto>,
        IBonCrudAppService<TKey, TPaginateDto, TCreateInput, TUpdateInput, TGetOutputDto, TGetListOutputDto>
    where TEntity : class, IBonEntity<TKey>
    where TGetListOutputDto : class
    where TGetOutputDto : class
    where TCreateInput : class
    where TUpdateInput : class
    where TPaginateDto : IBonPaginateDto
{
    protected virtual IBonRepository<TEntity, TKey> WriteRepository =>
        LazyServiceProvider.LazyGetRequiredService<IBonRepository<TEntity, TKey>>();

    public virtual async Task<ServiceResult<TGetOutputDto>> CreateAsync(TCreateInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();
        var entity = MapCreateDtoToEntity(input);
        entity = await WriteRepository.AddAsync(entity, autoSave: true, cancellationToken);
        return ServiceResult<TGetOutputDto>.Success(MapToDetailDto(entity));
    }

    public virtual async Task<ServiceResult<TGetOutputDto>> UpdateAsync(TKey id, TUpdateInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();
        var entity = await WriteRepository.FindByIdAsync(id, cancellationToken);
        if (entity is null)
            return ServiceResult<TGetOutputDto>.Failure("Entity not found.", "NotFound");

        var originalId = entity.Id;
        var originalTenant = (entity as IBonMultiTenant)?.TenantId;
        MapUpdateDtoToEntity(input, entity);
        if (!EqualityComparer<TKey>.Default.Equals(originalId, entity.Id) ||
            originalTenant != (entity as IBonMultiTenant)?.TenantId)
            throw new InvalidOperationException("Update mapping must not change entity identity or tenant.");
        await WriteRepository.UpdateAsync(entity, autoSave: true, cancellationToken);
        return ServiceResult<TGetOutputDto>.Success(MapToDetailDto(entity));
    }

    public virtual async Task<ServiceResult> DeleteAsync(TKey id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);
        cancellationToken.ThrowIfCancellationRequested();
        var entity = await WriteRepository.FindByIdAsync(id, cancellationToken);
        if (entity is null)
            return ServiceResult.Failure("Entity not found.", "NotFound");

        await WriteRepository.DeleteAsync(entity, autoSave: true, cancellationToken);
        return ServiceResult.Success();
    }

    protected virtual TEntity MapCreateDtoToEntity(TCreateInput input) => Mapper.Map<TCreateInput, TEntity>(input);
    protected virtual void MapUpdateDtoToEntity(TUpdateInput input, TEntity entity) => Mapper.Map(input, entity);
}
