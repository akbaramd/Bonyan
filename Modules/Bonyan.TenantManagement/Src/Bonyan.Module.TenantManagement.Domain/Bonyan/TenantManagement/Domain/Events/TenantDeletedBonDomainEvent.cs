using Bonyan.Domain.Events;

namespace Bonyan.TenantManagement.Domain.Events;

public class TenantDeletedBonDomainEvent : BonDomainEvent
{
    public TenantDeletedBonDomainEvent(BonTenantId bonTenantId)
    {
        BonTenantId = bonTenantId;
    }

    public BonTenantId BonTenantId { get; set; }
}