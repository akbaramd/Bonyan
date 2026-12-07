using Bonyan.Domain.Audit.Abstractions;

namespace Bonyan.Application.Dto;

public abstract class BonModificationAuditableAggregateRootDto : BonCreationAuditableAggregateRootDto, IBonModificationAuditable
{
  public DateTime? ModifiedAt { get; set; }
}

public abstract class BonModificationAuditableAggregateRootDto<TId> : BonCreationAuditableAggregateRootDto<TId>, IBonModificationAuditable
{
  public DateTime? ModifiedAt { get; set; }
}
