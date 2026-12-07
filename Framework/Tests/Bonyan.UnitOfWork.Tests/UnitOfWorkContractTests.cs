using Bonyan.Modularity;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.UnitOfWork.Tests;

public sealed class UnitOfWorkContractTests
{
    [Fact]
    public async Task ModuleRegistrationSupportsTransactionDisablingWithoutMutatingOptions()
    {
        var services = new ServiceCollection();
        services.AddAlwaysDisableUnitOfWorkTransaction();
        await using var application = new BonModularityApplication<BonUnitOfWorkModule>(services, "uow-test", "Unit of Work");
        var manager = application.ServiceProvider.GetRequiredService<IBonUnitOfWorkManager>();
        Assert.IsType<AlwaysDisableTransactionsBonUnitOfWorkManager>(manager);
        var options = new BonUnitOfWorkOptions(true);
        await using (var scope = manager.Begin(options))
        {
            Assert.False(scope.Options.IsTransactional);
            Assert.True(options.IsTransactional);
            await scope.CompleteAsync();
        }
        await using var reserved = manager.Reserve("test");
        Assert.False(manager.TryBeginReserved("other"));
        Assert.True(manager.TryBeginReserved("test"));
        Assert.False(reserved.Options.IsTransactional);
        await reserved.CompleteAsync();
    }

    [Fact]
    public async Task ChildDelegatesResourcesAndItemsToOwner()
    {
        await using var environment = new TestEnvironment();
        await using var owner = environment.Manager.Begin(isTransactional: true);
        await using var child = environment.Manager.Begin(isTransactional: true);
        var trace = new List<string>();
        var database = new DatabaseApi(trace);
        var transaction = new TransactionApi(trace);
        Assert.Same(database, child.GetOrAddDatabaseApi("db", () => database));
        Assert.Same(database, await child.GetOrAddDatabaseApiAsync("db", _ => throw new InvalidOperationException()));
        Assert.Same(database, child.FindDatabaseApi("db"));
        Assert.Same(transaction, child.GetOrAddTransactionApi("tx", () => transaction));
        Assert.Same(transaction, child.GetOrAddTransactionApi("tx", () => throw new InvalidOperationException()));
        Assert.Same(transaction, child.FindTransactionApi("tx"));
        Assert.Null(child.GetItemOrDefault<string>("missing"));
        child.AddItem("key", "value");
        Assert.Equal("value", owner.GetOrAddItem("key", _ => "other"));
        owner.RemoveItem("key");
        Assert.Null(child.GetItemOrDefault<string>("key"));
        Assert.Throws<InvalidOperationException>(() => child.GetOrAddItem<string>("null", _ => null!));
        child.OnCompleted(() => { trace.Add("callback"); return Task.CompletedTask; });
        await child.SaveChangesAsync();
        await child.CompleteAsync();
        Assert.Throws<InvalidOperationException>(() => child.FindDatabaseApi("db"));
        Assert.Equal(0, transaction.Commits);
        await owner.CompleteAsync();
        Assert.Equal(new[] { "save", "save", "commit", "callback" }, trace);
    }

    [Fact]
    public async Task ExplicitRollbackFailureDoesNotPreventOtherRollbackOrCleanup()
    {
        await using var environment = new TestEnvironment();
        await using var owner = environment.Manager.Begin(new(true) { AllowMultipleTransactions = true });
        var first = new TransactionApi([]) { RollbackFailure = new IOException("rollback") };
        var second = new TransactionApi([]);
        owner.AddTransactionApi("a", first);
        owner.AddTransactionApi("b", second);
        await Assert.ThrowsAsync<AggregateException>(() => owner.RollbackAsync());
        Assert.Equal(BonUnitOfWorkState.Faulted, owner.State);
        await owner.DisposeAsync();
        Assert.Equal(1, first.Rollbacks);
        Assert.Equal(1, second.Rollbacks);
        Assert.Equal(1, first.Disposals);
        Assert.Equal(1, second.Disposals);
    }

    [Fact]
    public async Task SynchronousDisposalReleasesAsyncOnlyScopeResources()
    {
        await using var environment = new TestEnvironment();
        var owner = environment.Manager.Begin();
        var marker = owner.ServiceProvider.GetRequiredService<AsyncScopeResource>();
        owner.Dispose();
        Assert.Equal(1, marker.Disposals);
        Assert.True(owner.IsDisposed);
        Assert.Null(environment.Manager.Current);
    }

    [Fact]
    public async Task DisposalCannotRacePostCommitCallbacks()
    {
        await using var environment = new TestEnvironment();
        await using var owner = environment.Manager.Begin();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        owner.OnCompleted(async () => { entered.SetResult(); await release.Task; });
        var completion = owner.CompleteAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            Assert.True(owner.IsCompleted);
            await Assert.ThrowsAsync<InvalidOperationException>(() => owner.DisposeAsync().AsTask());
        }
        finally { release.SetResult(); }
        await completion;
    }

    [Fact]
    public async Task InvalidDefaultsFailBeforeAnAmbientOwnerIsPublished()
    {
        await using var environment = new TestEnvironment(defaults: new() { MaxEventDispatchCycles = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => environment.Manager.Begin());
        Assert.Null(environment.Manager.Current);
    }

    [Theory]
    [InlineData(UnitOfWorkTransactionBehavior.Enabled, false, true)]
    [InlineData(UnitOfWorkTransactionBehavior.Disabled, true, false)]
    [InlineData(UnitOfWorkTransactionBehavior.Auto, true, true)]
    [InlineData(UnitOfWorkTransactionBehavior.Auto, false, false)]
    public void DefaultTransactionPolicyIsDeterministic(UnitOfWorkTransactionBehavior behavior, bool autoValue, bool expected)
    {
        Assert.Equal(expected, new BonUnitOfWorkDefaultOptions { TransactionBehavior = behavior }.CalculateIsTransactional(autoValue));
    }
}