using Bonyan.Domain.Audit.Abstractions;

namespace Bonyan.Application.Dto;

public abstract class BonCreationAuditableAggregateRootDto : BonAggregateRootDto, IBonCreationAuditable
{
  public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public abstract class BonCreationAuditableAggregateRootDto<TId> : BonAggregateRootDto<TId>, IBonCreationAuditable
{
  public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
