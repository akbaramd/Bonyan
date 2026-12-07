using Bonyan.Application.Dto;
using Bonyan.Domain.Entity;

namespace Bonyan.Application.Services;

public class BonCrudAppService<TEntity, TKey, TGetOutputDto>
    : BonCrudAppService<TEntity, TKey, BonPaginateDto, TGetOutputDto>
    where TEntity : class, IBonEntity<TKey>
    where TGetOutputDto : class, IBonEntityDto<TKey>;

public class BonCrudAppService<TEntity, TKey, TPaginateDto, TGetOutputDto>
    : BonCrudAppService<TEntity, TKey, TPaginateDto, TGetOutputDto, TGetOutputDto>
    where TEntity : class, IBonEntity<TKey>
    where TGetOutputDto : class
    where TPaginateDto : BonPaginateDto;

public class BonCrudAppService<TEntity, TKey, TPaginateDto, TGetOutputDto, TGetListOutputDto>
    : BonCrudAppService<TEntity, TKey, TPaginateDto, TGetOutputDto, TGetListOutputDto, TGetOutputDto>
    where TEntity : class, IBonEntity<TKey>
    where TGetListOutputDto : class
    where TGetOutputDto : class
    where TPaginateDto : BonPaginateDto;

public class BonCrudAppService<TEntity, TKey, TPaginateDto, TGetOutputDto, TGetListOutputDto, TCreateUpdateInput>
    : BonCrudAppService<TEntity, TKey, TPaginateDto, TGetOutputDto, TGetListOutputDto, TCreateUpdateInput,
        TCreateUpdateInput>
    where TEntity : class, IBonEntity<TKey>
    where TGetListOutputDto : class
    where TGetOutputDto : class
    where TCreateUpdateInput : class
    where TPaginateDto : BonPaginateDto;

public class BonCrudAppService<TEntity, TKey, TPaginateDto, TGetOutputDto, TGetListOutputDto, TCreateInput, TUpdateInput>
    : AbstractCrudAppService<TEntity, TKey, TPaginateDto, TGetOutputDto, TGetListOutputDto, TCreateInput, TUpdateInput>
    where TEntity : class, IBonEntity<TKey>
    where TGetListOutputDto : class
    where TGetOutputDto : class
    where TCreateInput : class
    where TUpdateInput : class
    where TPaginateDto : IBonPaginateDto;
