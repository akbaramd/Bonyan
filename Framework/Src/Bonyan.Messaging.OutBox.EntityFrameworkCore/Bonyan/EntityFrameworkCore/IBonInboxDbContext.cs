using Microsoft.EntityFrameworkCore;

namespace Bonyan.EntityFrameworkCore;

/// <summary>The inbox table must belong to the same physical transaction as consumer business data.</summary>
public interface IBonInboxDbContext : IEfDbContext
{
    DbSet<BonInboxMessage> InboxMessages { get; }
}
