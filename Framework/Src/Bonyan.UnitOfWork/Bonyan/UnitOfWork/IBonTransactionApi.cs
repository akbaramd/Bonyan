namespace Bonyan.UnitOfWork;

public interface IBonTransactionApi : IDisposable, IAsyncDisposable, ISupportsRollback
{
    ValueTask IAsyncDisposable.DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }

    Task CommitAsync(CancellationToken cancellationToken = default);
}
