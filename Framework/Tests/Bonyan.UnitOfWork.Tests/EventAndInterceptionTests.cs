using Bonyan.Castle.DynamicProxy;
using Bonyan.Exceptions;
using Bonyan.Operations;
using Castle.DynamicProxy;
using Microsoft.Extensions.Options;

namespace Bonyan.UnitOfWork.Tests;

public sealed class EventAndInterceptionTests
{
    [Fact]
    public async Task EventsAreDispatchedInOrderAndRecursiveEventsAreFlushedBeforeCommit()
    {
        var trace = new List<string>();
        var publisher = new RecordingPublisher(trace);
        await using var environment = new TestEnvironment(publisher);
        await using var uow = environment.Manager.Begin(isTransactional: true);
        uow.AddDatabaseApi("db", new DatabaseApi(trace));
        uow.AddTransactionApi("tx", new TransactionApi(trace));
        publisher.OnLocal = value => { if (value == "first") uow.EnqueueLocalEvent("generated"); };
        uow.AddOrReplaceLocalEvent(new(typeof(string), "second", 20));
        uow.AddOrReplaceLocalEvent(new(typeof(string), "first", 10));
        uow.EnqueueDistributedEvent("outbox");
        await uow.CompleteAsync();
        Assert.Equal(new[] { "save", "local:first", "local:second", "distributed:outbox", "save", "local:generated", "save", "commit" }, trace);
    }

    [Fact]
    public async Task EventReplacementUsesExplicitSelector()
    {
        var trace = new List<string>();
        await using var environment = new TestEnvironment(new RecordingPublisher(trace));
        await using var uow = environment.Manager.Begin();
        uow.AddOrReplaceLocalEvent(new(typeof(string), "old", 1));
        uow.AddOrReplaceLocalEvent(new(typeof(string), "new", 2), record => Equals(record.EventData, "old"));
        await uow.CompleteAsync();
        Assert.Equal(new[] { "local:new" }, trace);
    }

    [Fact]
    public async Task EventRecursionLimitFailsAndRollsBack()
    {
        var publisher = new RecordingPublisher([]);
        await using var environment = new TestEnvironment(publisher, new() { MaxEventDispatchCycles = 2 });
        await using var uow = environment.Manager.Begin(isTransactional: true);
        var tx = new TransactionApi([]);
        uow.AddTransactionApi("tx", tx);
        publisher.OnLocal = _ => uow.EnqueueLocalEvent("again");
        uow.EnqueueLocalEvent("first");
        await Assert.ThrowsAsync<BonException>(() => uow.CompleteAsync());
        Assert.Equal(1, tx.Rollbacks);
        Assert.Equal(0, tx.Commits);
    }

    [Fact]
    public async Task MissingDispatcherFailsRatherThanDroppingQueuedEvent()
    {
        await using var environment = new TestEnvironment();
        await using var uow = environment.Manager.Begin(isTransactional: true);
        var tx = new TransactionApi([]);
        uow.AddTransactionApi("tx", tx);
        uow.EnqueueDistributedEvent("unhandled");
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.CompleteAsync());
        Assert.Equal(0, tx.Commits);
        Assert.Equal(1, tx.Rollbacks);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ActualCastleInterceptorCommitsSuccessAndRollsBackFailure(bool success)
    {
        await using var environment = new TestEnvironment();
        var tx = new TransactionApi([]);
        var target = new Service(environment.Manager, tx);
        var proxy = Proxy(environment, target);
        var result = await proxy.ExecuteAsync(success);
        Assert.Equal(success, result.IsSuccess);
        Assert.Equal(success ? 1 : 0, tx.Commits);
        Assert.Equal(success ? 0 : 1, tx.Rollbacks);
        Assert.Equal(1, tx.Disposals);
        Assert.Null(environment.Manager.Current);
    }

    [Fact]
    public async Task ReservedInterceptorFailureMarksOuterForRollback()
    {
        await using var environment = new TestEnvironment();
        var tx = new TransactionApi([]);
        var proxy = Proxy(environment, new Service(environment.Manager, tx));
        await using var reserved = environment.Manager.Reserve(BonUnitOfWork.UnitOfWorkReservationName);
        var result = await proxy.ExecuteAsync(false);
        Assert.False(result.IsSuccess);
        Assert.True(reserved.IsRollbackOnly);
        Assert.Equal(0, tx.Rollbacks);
        await reserved.RollbackAsync();
        Assert.Equal(1, tx.Rollbacks);
    }

    [Fact]
    public async Task InterfacePolicyAndCancellationPropagateThroughProxy()
    {
        await using var environment = new TestEnvironment();
        var tx = new TransactionApi([]);
        var target = new Service(environment.Manager, tx);
        var proxy = Proxy(environment, target);
        var token = new CancellationToken(true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => proxy.ExecuteAsync(true, token));
        Assert.Equal(0, target.Calls);
        Assert.Null(environment.Manager.Current);
        Assert.False(BonUnitOfWorkHelper.IsUnitOfWorkMethod(typeof(Service).GetProperty(nameof(Service.Calls))!.GetMethod!, out _));
    }

    [Fact]
    public async Task RequiresNewAttributeDoesNotInitializeAnOuterReservation()
    {
        await using var environment = new TestEnvironment();
        var tx = new TransactionApi([]);
        var proxy = Proxy(environment, new Service(environment.Manager, tx));
        await using var reserved = environment.Manager.Reserve(BonUnitOfWork.UnitOfWorkReservationName);
        await proxy.IndependentAsync();
        Assert.True(reserved.IsReserved);
        Assert.Equal(1, tx.Commits);
        await reserved.CompleteAsync();
    }

    private static IService Proxy(TestEnvironment environment, Service target)
    {
        var interceptor = new BonUnitOfWorkInterceptor(environment.Manager,
            Options.Create(new BonUnitOfWorkDefaultOptions()), new NullUnitOfWorkTransactionBehaviourProvider());
        return new ProxyGenerator().CreateInterfaceProxyWithTarget<IService>(target,
            new BonAsyncDeterminationInterceptor<BonUnitOfWorkInterceptor>(interceptor));
    }

    public interface IService
    {
        [BonUnitOfWork(true)]
        Task<Outcome> ExecuteAsync(bool success, CancellationToken cancellationToken = default);
        [BonUnitOfWork(true, RequiresNew = true)]
        Task IndependentAsync();
    }

    public sealed record Outcome(bool IsSuccess) : IBonOperationResult;

    private sealed class Service(IBonUnitOfWorkManager manager, IBonTransactionApi transaction) : IService
    {
        public int Calls { get; private set; }

        public async Task<Outcome> ExecuteAsync(bool success, CancellationToken cancellationToken = default)
        {
            Calls++;
            await Task.Yield();
            Assert.True(manager.Current!.Options.IsTransactional);
            manager.Current.AddTransactionApi("tx", transaction);
            cancellationToken.ThrowIfCancellationRequested();
            return new(success);
        }

        public async Task IndependentAsync()
        {
            await Task.Yield();
            manager.Current!.AddTransactionApi("tx", transaction);
        }
    }

    private sealed class RecordingPublisher(List<string> trace) : IUnitOfWorkEventPublisher
    {
        public Action<string>? OnLocal { get; set; }
        public Task PublishLocalEventsAsync(IEnumerable<UnitOfWorkEventRecord> localEvents, CancellationToken cancellationToken = default)
        {
            foreach (var record in localEvents)
            {
                trace.Add($"local:{record.EventData}");
                OnLocal?.Invoke((string)record.EventData);
            }
            return Task.CompletedTask;
        }

        public Task PublishDistributedEventsAsync(IEnumerable<UnitOfWorkEventRecord> distributedEvents, CancellationToken cancellationToken = default)
        {
            foreach (var record in distributedEvents) trace.Add($"distributed:{record.EventData}");
            return Task.CompletedTask;
        }
    }
}