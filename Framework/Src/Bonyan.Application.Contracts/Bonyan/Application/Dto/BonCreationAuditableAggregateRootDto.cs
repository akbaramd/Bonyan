using Bonyan.Domain.Audit.Abstractions;

namespace Bonyan.Application.Dto;

public abstract class BonCreationAuditableAggregateRootDto : BonAggregateRootDto, IBonCreationAuditable
{
  public DateTime CreatedAt { get; set; }
}

public abstract class BonCreationAuditableAggregateRootDto<TId> : BonAggregateRootDto<TId>, IBonCreationAuditable
{
  public DateTime CreatedAt { get; set; }
}
