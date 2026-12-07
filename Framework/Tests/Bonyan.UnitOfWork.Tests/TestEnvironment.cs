using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bonyan.UnitOfWork.Tests;

internal sealed class TestEnvironment : IAsyncDisposable
{
    public ServiceProvider Services { get; }
    public IBonUnitOfWorkManager Manager => Services.GetRequiredService<IBonUnitOfWorkManager>();
    public IBonAmbientBonUnitOfWork Ambient => Services.GetRequiredService<IBonAmbientBonUnitOfWork>();

    public TestEnvironment(IUnitOfWorkEventPublisher? publisher = null, BonUnitOfWorkDefaultOptions? defaults = null)
    {
        Services = new ServiceCollection()
            .AddSingleton<IBonAmbientBonUnitOfWork, BonAmbientBonUnitOfWork>()
            .AddSingleton<IBonUnitOfWorkManager, BonUnitOfWorkManager>()
            .AddSingleton<IOptions<BonUnitOfWorkDefaultOptions>>(Options.Create(defaults ?? new()))
            .AddSingleton<IUnitOfWorkEventPublisher>(publisher ?? new BonUnitOfWorkEventPublisher([]))
            .AddTransient<IBonUnitOfWork, BonUnitOfWork>()
            .AddScoped<AsyncScopeResource>()
            .BuildServiceProvider();
    }

    public ValueTask DisposeAsync() => Services.DisposeAsync();
}

internal sealed class AsyncScopeResource : IAsyncDisposable
{
    public int Disposals { get; private set; }
    public ValueTask DisposeAsync() { Disposals++; return ValueTask.CompletedTask; }
}

internal sealed class DatabaseApi(List<string> trace) : IBonDatabaseApi, ISupportsSavingChanges, ISupportsRollback
{
    public Exception? SaveFailure { get; init; }
    public Exception? RollbackFailure { get; init; }
    public Func<CancellationToken, Task>? SaveAction { get; init; }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        trace.Add("save");
        if (SaveFailure is not null) throw SaveFailure;
        return SaveAction?.Invoke(cancellationToken) ?? Task.CompletedTask;
    }

    public Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        trace.Add("clear");
        if (RollbackFailure is not null) throw RollbackFailure;
        return Task.CompletedTask;
    }
}

internal sealed class TransactionApi(List<string> trace) : IBonTransactionApi
{
    public int Commits { get; private set; }
    public int Rollbacks { get; private set; }
    public int Disposals { get; private set; }
    public Exception? CommitFailure { get; init; }
    public Exception? RollbackFailure { get; init; }

    public Task CommitAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Commits++;
        trace.Add("commit");
        if (CommitFailure is not null) throw CommitFailure;
        return Task.CompletedTask;
    }

    public Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Rollbacks++;
        trace.Add("rollback");
        if (RollbackFailure is not null) throw RollbackFailure;
        return Task.CompletedTask;
    }

    public void Dispose() { Disposals++; trace.Add("dispose"); }
}
