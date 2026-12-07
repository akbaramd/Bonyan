using Bonyan.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Bonyan.UnitOfWork;

/// <summary>Owns exactly one physical EF transaction. Attending contexts never commit it independently.</summary>
public class EfCoreBonTransactionApi(IDbContextTransaction dbContextTransaction, IEfDbContext starterDbContext)
    : IBonTransactionApi
{
    private int _disposed;
    public IDbContextTransaction DbContextTransaction { get; } = dbContextTransaction ?? throw new ArgumentNullException(nameof(dbContextTransaction));
    public IEfDbContext StarterDbContext { get; } = starterDbContext ?? throw new ArgumentNullException(nameof(starterDbContext));

    public Task CommitAsync(CancellationToken cancellationToken = default)
        => DbContextTransaction.CommitAsync(cancellationToken);

    public Task RollbackAsync(CancellationToken cancellationToken = default)
        => DbContextTransaction.RollbackAsync(cancellationToken);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0) DbContextTransaction.Dispose();
    }
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0) await DbContextTransaction.DisposeAsync();
    }
}
