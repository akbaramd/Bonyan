namespace Bonyan.Application.Dto;

/// <summary>A data-transfer representation of an entity, not a domain entity.</summary>
public abstract class BonEntityDto : IBonEntityDto;

/// <summary>A data-transfer representation with a strongly typed identity.</summary>
public abstract class BonEntityDto<TKey> : BonEntityDto, IBonEntityDto<TKey>
{
    public TKey Id { get; set; } = default!;
}
