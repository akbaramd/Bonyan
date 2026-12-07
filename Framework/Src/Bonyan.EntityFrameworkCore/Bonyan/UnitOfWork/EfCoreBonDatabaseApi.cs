using Bonyan.EntityFrameworkCore;

namespace Bonyan.UnitOfWork;

/// <summary>Adapts a DI-owned context to unit-of-work save and rollback cleanup.</summary>
public class EfCoreBonDatabaseApi(IEfDbContext dbContext, Guid? tenantId = null)
    : IBonDatabaseApi, ISupportsSavingChanges, ISupportsRollback
{
    public IEfDbContext DbContext { get; } = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    public Guid? TenantId { get; } = tenantId;

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        => DbContext.SaveChangesAsync(cancellationToken);

    public Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        // A rollback does not revert arbitrary CLR objects; discard tracked state.
        DbContext.ChangeTracker.Clear();
        return Task.CompletedTask;
    }
}
