namespace Bonyan.Application.Dto;

/// <summary>A data-transfer representation of an aggregate.</summary>
public abstract class BonAggregateRootDto : BonEntityDto, IBonAggregateRootDto;

/// <summary>A data-transfer representation of an aggregate with a strongly typed identity.</summary>
public abstract class BonAggregateRootDto<TKey> : BonEntityDto<TKey>, IBonAggregateRootDto<TKey>;
