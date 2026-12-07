using System.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.UnitOfWork.Tests;

public sealed class UnitOfWorkLifecycleTests
{
    [Fact]
    public async Task CommitSavesFirstAndRunsCallbacksAfterDurableBoundaryExactlyOnce()
    {
        await using var environment = new TestEnvironment();
        await using var uow = environment.Manager.Begin(isTransactional: true);
        var trace = new List<string>();
        var transaction = new TransactionApi(trace);
        uow.AddDatabaseApi("db", new DatabaseApi(trace));
        uow.AddTransactionApi("tx", transaction);
        uow.OnCompleted(() => { Assert.True(uow.IsCompleted); trace.Add("completed"); return Task.CompletedTask; });

        await uow.CompleteAsync();
        Assert.Equal(BonUnitOfWorkState.Committed, uow.State);
        Assert.Equal(new[] { "save", "commit", "completed" }, trace);
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.CompleteAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.RollbackAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.SaveChangesAsync());
        await uow.DisposeAsync();
        await uow.DisposeAsync();
        Assert.Equal(1, transaction.Disposals);
        Assert.Equal(0, transaction.Rollbacks);
        Assert.Null(environment.Manager.Current);
    }

    [Fact]
    public async Task AbandonedOwnerRollsBackAndDisposesEvenWhenObserverThrows()
    {
        await using var environment = new TestEnvironment();
        var uow = environment.Manager.Begin(isTransactional: true);
        var transaction = new TransactionApi([]);
        uow.AddTransactionApi("tx", transaction);
        var marker = uow.ServiceProvider.GetRequiredService<AsyncScopeResource>();
        var failed = 0;
        var disposed = 0;
        uow.Failed += (_, _) => throw new FormatException("observer");
        uow.Failed += (_, _) => failed++;
        uow.Disposed += (_, _) => disposed++;
        await uow.DisposeAsync();

        Assert.Equal(BonUnitOfWorkState.RolledBack, uow.State);
        Assert.Equal(1, failed);
        Assert.Equal(1, disposed);
        Assert.IsType<FormatException>(Assert.Single(uow.CleanupErrors));
        Assert.Equal(1, marker.Disposals);
        Assert.Equal(1, transaction.Rollbacks);
        Assert.Equal(1, transaction.Disposals);
        Assert.Null(environment.Manager.Current);
    }

    [Fact]
    public async Task SaveFailurePreventsCommitEvenWhenCallerCatchesIt()
    {
        await using var environment = new TestEnvironment();
        await using var uow = environment.Manager.Begin(isTransactional: true);
        var expected = new FormatException("save");
        var transaction = new TransactionApi([]);
        uow.AddTransactionApi("tx", transaction);
        uow.AddDatabaseApi("db", new DatabaseApi([]) { SaveFailure = expected });
        Assert.Same(expected, await Assert.ThrowsAsync<FormatException>(() => uow.SaveChangesAsync()));
        Assert.True(uow.IsRollbackOnly);
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.CompleteAsync());
        Assert.Equal(BonUnitOfWorkState.Faulted, uow.State);
        Assert.Equal(0, transaction.Commits);
        Assert.Equal(1, transaction.Rollbacks);
    }

    [Fact]
    public async Task CompletionFailurePreservesPrimaryErrorAndCollectsAllRollbackFailures()
    {
        await using var environment = new TestEnvironment();
        await using var uow = environment.Manager.Begin(new(true) { AllowMultipleTransactions = true });
        var trace = new List<string>();
        var expected = new FormatException("primary");
        var first = new TransactionApi(trace) { RollbackFailure = new IOException("rollback") };
        var second = new TransactionApi(trace);
        uow.AddTransactionApi("a", first);
        uow.AddTransactionApi("b", second);
        uow.AddDatabaseApi("db", new DatabaseApi(trace) { SaveFailure = expected, RollbackFailure = new IOException("clear") });
        var failure = await Assert.ThrowsAsync<FormatException>(() => uow.CompleteAsync());
        Assert.Same(expected, failure);
        Assert.Equal(2, Assert.IsType<AggregateException>(failure.Data["Bonyan.UnitOfWork.RollbackError"]).InnerExceptions.Count);
        Assert.Equal(1, first.Rollbacks);
        Assert.Equal(1, second.Rollbacks);
        Assert.Contains("clear", trace);
        Assert.Equal(BonUnitOfWorkState.Faulted, uow.State);
    }

    [Fact]
    public async Task ExplicitRollbackIgnoresCancelledOperationTokenAndNeverCommits()
    {
        await using var environment = new TestEnvironment();
        await using var uow = environment.Manager.Begin(isTransactional: true);
        var tx = new TransactionApi([]);
        uow.AddTransactionApi("tx", tx);
        await uow.RollbackAsync(new CancellationToken(true));
        await uow.RollbackAsync();
        Assert.Equal(BonUnitOfWorkState.RolledBack, uow.State);
        Assert.Equal(1, tx.Rollbacks);
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.CompleteAsync());
        Assert.Throws<InvalidOperationException>(() => environment.Manager.Begin(isTransactional: true));
    }

    [Fact]
    public async Task PartialCommitIsReportedAndConfirmedCommitIsNeverRolledBack()
    {
        await using var environment = new TestEnvironment();
        await using var uow = environment.Manager.Begin(new(true) { AllowMultipleTransactions = true });
        var first = new TransactionApi([]);
        var second = new TransactionApi([]) { CommitFailure = new IOException("commit") };
        var third = new TransactionApi([]);
        uow.AddTransactionApi("a", first);
        uow.AddTransactionApi("b", second);
        uow.AddTransactionApi("c", third);
        var error = await Assert.ThrowsAsync<IOException>(() => uow.CompleteAsync());
        Assert.Equal(true, error.Data["Bonyan.UnitOfWork.CommitOutcomeUnknown"]);
        Assert.Equal(1, error.Data["Bonyan.UnitOfWork.CommittedTransactionCount"]);
        Assert.Equal(1, first.Commits);
        Assert.Equal(0, first.Rollbacks);
        Assert.Equal(1, second.Rollbacks);
        Assert.Equal(1, third.Rollbacks);
        Assert.Equal(0, third.Commits);
    }

    [Fact]
    public async Task PostCommitFailureDoesNotRollbackAndAllCallbacksRun()
    {
        await using var environment = new TestEnvironment();
        await using var uow = environment.Manager.Begin(isTransactional: true);
        var tx = new TransactionApi([]);
        uow.AddTransactionApi("tx", tx);
        var calls = 0;
        uow.OnCompleted(() => throw new FormatException("post-commit"));
        uow.OnCompleted(() => { calls++; return Task.CompletedTask; });
        var failure = await Assert.ThrowsAsync<AggregateException>(() => uow.CompleteAsync());
        Assert.Single(failure.InnerExceptions);
        Assert.True(uow.IsCompleted);
        Assert.Equal(1, calls);
        Assert.Equal(0, tx.Rollbacks);
    }

    [Fact]
    public async Task DefaultPolicyRejectsIndependentTransactionsAndNontransactionalEnlistment()
    {
        await using var environment = new TestEnvironment();
        await using (var uow = environment.Manager.Begin(isTransactional: true))
        {
            uow.AddTransactionApi("first", new TransactionApi([]));
            Assert.Throws<InvalidOperationException>(() => uow.AddTransactionApi("second", new TransactionApi([])));
            Assert.Throws<InvalidOperationException>(() => uow.GetOrAddTransactionApi("second", () => throw new Exception("factory must not run")));
            await uow.CompleteAsync();
        }
        await using var read = environment.Manager.Begin();
        Assert.Throws<InvalidOperationException>(() => read.AddTransactionApi("tx", new TransactionApi([])));
    }

    [Fact]
    public async Task CancellationBeforeSaveRollsBackWithoutInvokingDatabase()
    {
        await using var environment = new TestEnvironment();
        await using var uow = environment.Manager.Begin(isTransactional: true);
        var trace = new List<string>();
        uow.AddDatabaseApi("db", new DatabaseApi(trace));
        uow.AddTransactionApi("tx", new TransactionApi(trace));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => uow.CompleteAsync(new CancellationToken(true)));
        Assert.DoesNotContain("save", trace);
        Assert.Equal(BonUnitOfWorkState.Faulted, uow.State);
        Assert.Contains("rollback", trace);
    }

    [Fact]
    public async Task DeadlineCancelsSaveAndRollsBack()
    {
        await using var environment = new TestEnvironment();
        await using var uow = environment.Manager.Begin(new(true, timeout: 500));
        var trace = new List<string>();
        uow.AddTransactionApi("tx", new TransactionApi(trace));
        uow.AddDatabaseApi("db", new DatabaseApi(trace) { SaveAction = token => Task.Delay(Timeout.InfiniteTimeSpan, token) });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => uow.CompleteAsync().WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(uow.TimeoutToken.IsCancellationRequested);
        Assert.Contains("rollback", trace);
        Assert.DoesNotContain("commit", trace);
    }

    [Fact]
    public async Task ConcurrentCompletionAndRollbackAreRejectedWhileSaveIsInFlight()
    {
        await using var environment = new TestEnvironment();
        await using var uow = environment.Manager.Begin(isTransactional: true);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        uow.AddDatabaseApi("db", new DatabaseApi([]) { SaveAction = async _ => { entered.SetResult(); await release.Task; } });
        var completion = uow.CompleteAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => uow.CompleteAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => uow.RollbackAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => uow.SaveChangesAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => uow.DisposeAsync().AsTask());
        }
        finally { release.SetResult(); }
        await completion;
        Assert.True(uow.IsCompleted);
    }

    [Fact]
    public async Task AsyncDatabaseFactoryRunsOncePerKeyAcrossConcurrentRequests()
    {
        await using var environment = new TestEnvironment();
        await using var uow = environment.Manager.Begin();
        var created = 0;
        var database = new DatabaseApi([]);
        var tasks = Enumerable.Range(0, 64).Select(_ => uow.GetOrAddDatabaseApiAsync("db", async token =>
        {
            Interlocked.Increment(ref created);
            await Task.Yield();
            return database;
        })).ToArray();
        var results = await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.All(results, result => Assert.Same(database, result));
        Assert.Equal(1, created);
        Assert.Same(database, uow.GetOrAddDatabaseApi("db", () => throw new Exception("not called")));
        await uow.CompleteAsync();
    }

    [Fact]
    public async Task FailedDatabaseFactoryCannotBeRetriedInSameTransaction()
    {
        await using var environment = new TestEnvironment();
        await using var uow = environment.Manager.Begin();
        await Assert.ThrowsAsync<IOException>(() => uow.GetOrAddDatabaseApiAsync("db", _ => throw new IOException("creation")));
        Assert.True(uow.IsRollbackOnly);
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.GetOrAddDatabaseApiAsync("db", _ => Task.FromResult<IBonDatabaseApi>(new DatabaseApi([]))));
    }

    [Fact]
    public async Task RecursiveAsyncFactoryFailsInsteadOfDeadlocking()
    {
        await using var environment = new TestEnvironment();
        await using var uow = environment.Manager.Begin();
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.GetOrAddDatabaseApiAsync("a",
            token => uow.GetOrAddDatabaseApiAsync("b", _ => Task.FromResult<IBonDatabaseApi>(new DatabaseApi([])), token))
            .WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(uow.IsRollbackOnly);
    }

    [Fact]
    public async Task OptionsAreValidatedAndSnapshotted()
    {
        await using var environment = new TestEnvironment(defaults: new() { IsolationLevel = IsolationLevel.Serializable, Timeout = 10000 });
        var options = new BonUnitOfWorkOptions(true);
        await using var uow = environment.Manager.Begin(options);
        options.IsTransactional = false;
        ((BonUnitOfWorkOptions)uow.Options).IsTransactional = false;
        Assert.True(uow.Options.IsTransactional);
        Assert.Equal(IsolationLevel.Serializable, uow.Options.IsolationLevel);
        Assert.Equal(10000, uow.Options.Timeout);
        Assert.Throws<ArgumentOutOfRangeException>(() => environment.Manager.Begin(new(timeout: 0), true));
        Assert.Same(uow, environment.Manager.Current);
    }
}
