namespace Bonyan.UnitOfWork.Tests;

public sealed class CommitBoundaryTests
{
    [Fact]
    public async Task CommitSealsResourcesAndRejectsLateMutations()
    {
        await using var environment = new TestEnvironment();
        await using var owner = environment.Manager.Begin(isTransactional: true);
        var transaction = new BlockingTransaction();
        owner.AddTransactionApi("tx", transaction);
        var completing = owner.CompleteAsync();
        await transaction.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            Assert.Equal(BonUnitOfWorkState.Committing, owner.State);
            Assert.Null(environment.Manager.Current);
            Assert.Throws<InvalidOperationException>(() => environment.Manager.Begin());
            Assert.Throws<InvalidOperationException>(() => owner.EnqueueLocalEvent("late"));
            Assert.Throws<InvalidOperationException>(() => owner.AddDatabaseApi("late", new DatabaseApi([])));
            Assert.Throws<InvalidOperationException>(() => owner.AddTransactionApi("late", new TransactionApi([])));
            Assert.Throws<InvalidOperationException>(() => owner.MarkRollbackOnly());
            await Assert.ThrowsAsync<InvalidOperationException>(() => owner.SaveChangesAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => owner.RollbackAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => owner.DisposeAsync().AsTask());
        }
        finally { transaction.Release.TrySetResult(); }
        await completing;
        Assert.True(owner.IsCompleted);
    }

    [Fact]
    public async Task ExternalFlowCannotAddWorkDuringCompletion()
    {
        await using var environment = new TestEnvironment();
        await using var owner = environment.Manager.Begin(isTransactional: true);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        owner.AddDatabaseApi("db", new DatabaseApi([]) { SaveAction = async _ => { entered.SetResult(); await release.Task; } });
        var completing = owner.CompleteAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            Assert.Throws<InvalidOperationException>(() => owner.EnqueueDistributedEvent("late"));
            Assert.Throws<InvalidOperationException>(() => environment.Manager.Begin());
            owner.MarkRollbackOnly(new IOException("abort before commit"));
        }
        finally { release.TrySetResult(); }
        await Assert.ThrowsAsync<InvalidOperationException>(() => completing);
        Assert.Equal(BonUnitOfWorkState.Faulted, owner.State);
    }

    [Fact]
    public async Task OwnerCannotRollbackOrDisposeWhileChildIsActive()
    {
        await using var environment = new TestEnvironment();
        await using var owner = environment.Manager.Begin();
        await using (var child = environment.Manager.Begin())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => owner.RollbackAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => owner.DisposeAsync().AsTask());
            await child.CompleteAsync();
        }
        await owner.RollbackAsync();
        Assert.Equal(BonUnitOfWorkState.RolledBack, owner.State);
    }

    [Fact]
    public async Task SameDatabaseApiCannotBeRegisteredTwiceAndCachedLookupHonorsCancellation()
    {
        await using var environment = new TestEnvironment();
        await using var owner = environment.Manager.Begin();
        var api = new DatabaseApi([]);
        owner.AddDatabaseApi("db", api);
        Assert.Throws<InvalidOperationException>(() => owner.AddDatabaseApi("other", api));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            owner.GetOrAddDatabaseApiAsync("db", _ => Task.FromResult<IBonDatabaseApi>(api), new CancellationToken(true)));
        await owner.CompleteAsync();
    }

    private sealed class BlockingTransaction : IBonTransactionApi
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            Entered.SetResult();
            await Release.Task.WaitAsync(cancellationToken);
        }
        public Task RollbackAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Dispose() { }
    }
}
