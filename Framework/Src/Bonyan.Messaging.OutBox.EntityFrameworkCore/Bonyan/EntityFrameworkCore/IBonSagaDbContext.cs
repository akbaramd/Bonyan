using Microsoft.EntityFrameworkCore;

namespace Bonyan.EntityFrameworkCore;

/// <summary>All saga state, inbox and outbox tables must be enlisted in the same physical transaction.</summary>
public interface IBonSagaDbContext : IBonInboxDbContext, IBonOutBoxDbContext
{
    DbSet<BonSagaInstance> SagaInstances { get; }
}
