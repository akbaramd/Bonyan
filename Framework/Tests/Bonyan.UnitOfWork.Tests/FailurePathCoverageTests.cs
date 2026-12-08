using System.Reflection;
using System.Data;
using Bonyan.Castle.DynamicProxy;
using Castle.DynamicProxy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bonyan.UnitOfWork.Tests;

public sealed class FailurePathCoverageTests
{
    [Fact]
    public async Task ConstructorAndOwnerPolicyGuardsRejectInvalidArguments()
    {
        await using var environment = new TestEnvironment();
        var publisher = new NullUnitOfWorkEventPublisher();
        var options = Options.Create(new BonUnitOfWorkDefaultOptions());
        Assert.Throws<ArgumentNullException>(() => new BonUnitOfWork(null!, publisher, options));
        Assert.Throws<ArgumentNullException>(() => new BonUnitOfWork(environment.Services, null!, options));
        Assert.Throws<ArgumentNullException>(() => new BonUnitOfWork(environment.Services, publisher, null!));
        Assert.Throws<ArgumentNullException>(() => new BonUnitOfWork(environment.Services, publisher, new NullOptions()));
        await using var owner = environment.Manager.Begin();
        owner.AddItem("item", "value");
        Assert.Equal("value", owner.GetItemOrDefault<string>("item"));
        Assert.Throws<InvalidOperationException>(() => owner.GetOrAddTransactionApi("invalid", () => new TransactionApi([])));
        owner.MarkRollbackOnly();
        Assert.Throws<InvalidOperationException>(() => environment.Manager.Begin());
        await owner.RollbackAsync();
        var record = new UnitOfWorkEventRecord(typeof(string), "event", 1, false);
        await Assert.ThrowsAsync<InvalidOperationException>(() => publisher.PublishLocalEventsAsync([record]));
    }

    [Fact]
    public async Task DuplicateFactoryResultMarksOwnerRollbackOnly()
    {
        await using var environment = new TestEnvironment();
        var api = new DatabaseApi([]);
        await using (var owner = environment.Manager.Begin())
        {
            owner.AddDatabaseApi("first", api);
            Assert.Throws<InvalidOperationException>(() => owner.GetOrAddDatabaseApi("second", () => api));
            Assert.True(owner.IsRollbackOnly);
        }

        await using (var owner = environment.Manager.Begin())
        {
            owner.AddDatabaseApi("first", api);
            await Assert.ThrowsAsync<InvalidOperationException>(() => owner.GetOrAddDatabaseApiAsync("duplicate", _ => Task.FromResult<IBonDatabaseApi>(api)));
            Assert.True(owner.IsRollbackOnly);
        }

        await using (var owner = environment.Manager.Begin())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => owner.GetOrAddDatabaseApiAsync("null", _ => Task.FromResult<IBonDatabaseApi>(null!)));
            Assert.True(owner.IsRollbackOnly);
        }
    }

    [Fact]
    public async Task PendingFactoryPreventsSaveCompletionAndRollbackUntilItFinishes()
    {
        await using var environment = new TestEnvironment();
        await using var owner = environment.Manager.Begin();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var creating = owner.GetOrAddDatabaseApiAsync("db", async _ => { entered.TrySetResult(); await release.Task; return new DatabaseApi([]); });
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => owner.SaveChangesAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => owner.CompleteAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => owner.RollbackAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => owner.DisposeAsync().AsTask());
        }
        finally { release.SetResult(); }
        await creating;
        await owner.CompleteAsync();
    }

    [Fact]
    public async Task InflightManualSaveRejectsNewResourceOperations()
    {
        await using var environment = new TestEnvironment();
        await using var owner = environment.Manager.Begin();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        owner.AddDatabaseApi("db", new DatabaseApi([]) { SaveAction = async _ => { entered.TrySetResult(); await release.Task; } });
        var saving = owner.SaveChangesAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => owner.SaveChangesAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => owner.CompleteAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => owner.RollbackAsync());
            Assert.Throws<InvalidOperationException>(() => owner.AddDatabaseApi("new", new DatabaseApi([])));
            Assert.Throws<InvalidOperationException>(() => owner.GetOrAddDatabaseApi("new", () => new DatabaseApi([])));
        }
        finally { release.SetResult(); }
        await saving;
        await owner.CompleteAsync();
    }

    [Fact]
    public async Task PostCommitOverrideFailureDoesNotRollbackConfirmedTransaction()
    {
        await using var environment = new TestEnvironment();
        await using var owner = new CompletionFailureOwner(environment.Services);
        owner.Initialize(new(true));
        var tx = new TransactionApi([]);
        owner.AddTransactionApi("tx", tx);
        var failure = await Assert.ThrowsAsync<AggregateException>(() => owner.CompleteAsync());
        Assert.IsType<IOException>(Assert.Single(failure.InnerExceptions));
        Assert.True(owner.IsCompleted);
        Assert.Equal(1, tx.Commits);
        Assert.Equal(0, tx.Rollbacks);
    }

    [Fact]
    public async Task EventHandlerCannotLeaveAnUnfinishedChildAtCommitBoundary()
    {
        var dispatcher = new ChildCreatingDispatcher();
        await using var environment = new TestEnvironment(new BonUnitOfWorkEventPublisher([dispatcher]));
        dispatcher.Manager = environment.Manager;
        await using var owner = environment.Manager.Begin(isTransactional: true);
        owner.EnqueueLocalEvent("event");
        var tx = new TransactionApi([]);
        owner.AddTransactionApi("tx", tx);
        await Assert.ThrowsAsync<InvalidOperationException>(() => owner.CompleteAsync());
        Assert.Equal(BonUnitOfWorkState.Faulted, owner.State);
        Assert.Equal(0, tx.Commits);
        await dispatcher.Child!.DisposeAsync();
    }

    [Fact]
    public async Task InterceptorPreservesHandlerFailureWhenRollbackAlsoFails()
    {
        await using var environment = new TestEnvironment();
        var proxy = new ProxyGenerator().CreateInterfaceProxyWithTarget<IFailingService>(
            new FailingService(environment.Manager),
            new BonAsyncDeterminationInterceptor<BonUnitOfWorkInterceptor>(new(environment.Manager,
                Options.Create(new BonUnitOfWorkDefaultOptions()), new NullUnitOfWorkTransactionBehaviourProvider())));
        var failure = await Assert.ThrowsAsync<FormatException>(() => proxy.Execute());
        Assert.IsType<AggregateException>(failure.Data["Bonyan.UnitOfWork.RollbackError"]);
        Assert.Null(environment.Manager.Current);
    }

    [Fact]
    public void SameInterfacePoliciesDoNotConflict()
    {
        var method = typeof(Compatible).GetMethod(nameof(Compatible.Run))!;
        Assert.True(BonUnitOfWorkHelper.IsUnitOfWorkMethod(method, out var policy));
        Assert.True(policy!.IsTransactional);
        Assert.True(BonUnitOfWorkHelper.IsUnitOfWorkType(typeof(IMethodContractImplementation).GetTypeInfo()));
    }

    private sealed class NullOptions : IOptions<BonUnitOfWorkDefaultOptions>
    {
        public BonUnitOfWorkDefaultOptions Value => null!;
    }

    private sealed class CompletionFailureOwner(IServiceProvider services)
        : BonUnitOfWork(services, new NullUnitOfWorkEventPublisher(), Microsoft.Extensions.Options.Options.Create(new BonUnitOfWorkDefaultOptions()))
    {
        protected override Task OnCompletedAsync() => Task.FromException(new IOException("callback"));
    }

    private sealed class ChildCreatingDispatcher : IBonUnitOfWorkEventDispatcher
    {
        public IBonUnitOfWorkManager Manager { get; set; } = null!;
        public IBonUnitOfWork? Child { get; private set; }
        public bool CanDispatch(UnitOfWorkEventRecord record, BonUnitOfWorkEventChannel channel) => true;
        public Task DispatchAsync(UnitOfWorkEventRecord record, BonUnitOfWorkEventChannel channel, CancellationToken cancellationToken = default)
        { Child = Manager.Begin(); return Task.CompletedTask; }
    }

    public interface IFailingService { [BonUnitOfWork(true)] Task Execute(); }
    private sealed class FailingService(IBonUnitOfWorkManager manager) : IFailingService
    {
        public Task Execute()
        {
            manager.Current!.AddTransactionApi("tx", new TransactionApi([]) { RollbackFailure = new IOException("rollback") });
            throw new FormatException("handler");
        }
    }

    [BonUnitOfWork(true)] private interface IFirst { void Run(); }
    [BonUnitOfWork(true)] private interface ISecond { void Run(); }
    private sealed class Compatible : IFirst, ISecond { public void Run() { } }
    private interface IMethodContract { [BonUnitOfWork] void Execute(); }
    private sealed class IMethodContractImplementation : IMethodContract { public void Execute() { } }
}
