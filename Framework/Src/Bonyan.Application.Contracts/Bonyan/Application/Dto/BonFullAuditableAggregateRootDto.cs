using Bonyan.Domain.Audit.Abstractions;

namespace Bonyan.Application.Dto;

public abstract class BonFullAuditableAggregateRootDto : BonModificationAuditableAggregateRootDto, IBonFullAuditable
{
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
}

public abstract class BonFullAuditableAggregateRootDto<TId> : BonModificationAuditableAggregateRootDto<TId>,
    IBonFullAuditable
{
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
}
