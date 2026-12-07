namespace Bonyan.UnitOfWork.Tests;

public sealed class DistributedDeliveryTests
{
    [Fact]
    public async Task OutboxPersistsBeforeCommitAndDirectDeliveryRunsAfterCommit()
    {
        var trace = new List<string>();
        var outbox = new Dispatcher(trace, supportsOutbox: true);
        var direct = new Dispatcher(trace, supportsOutbox: false);
        await using var environment = new TestEnvironment(new BonUnitOfWorkEventPublisher([outbox, direct]));
        await using var uow = environment.Manager.Begin(isTransactional: true);
        uow.AddTransactionApi("tx", new TransactionApi(trace));
        uow.EnqueueDistributedEvent("direct", useOutbox: false);
        uow.EnqueueDistributedEvent("outbox", useOutbox: true);
        uow.OnCompleted(() => { trace.Add("callback"); return Task.CompletedTask; });
        await uow.CompleteAsync();
        Assert.Equal(new[] { "outbox", "commit", "direct", "callback" }, trace);
    }

    [Fact]
    public async Task DirectDeliveryIsNeverAttemptedWhenCommitFails()
    {
        var trace = new List<string>();
        await using var environment = new TestEnvironment(new BonUnitOfWorkEventPublisher([new Dispatcher(trace, false)]));
        await using var uow = environment.Manager.Begin(isTransactional: true);
        uow.AddTransactionApi("tx", new TransactionApi(trace) { CommitFailure = new IOException("commit") });
        uow.EnqueueDistributedEvent("direct", useOutbox: false);
        await Assert.ThrowsAsync<IOException>(() => uow.CompleteAsync());
        Assert.DoesNotContain("direct", trace);
    }

    [Fact]
    public async Task DirectDeliveryFailureAfterCommitDoesNotRollbackAndCallbacksStillRun()
    {
        var trace = new List<string>();
        var dispatcher = new Dispatcher(trace, false) { Fail = true };
        await using var environment = new TestEnvironment(new BonUnitOfWorkEventPublisher([dispatcher]));
        await using var uow = environment.Manager.Begin(isTransactional: true);
        var tx = new TransactionApi(trace);
        uow.AddTransactionApi("tx", tx);
        uow.EnqueueDistributedEvent("direct", useOutbox: false);
        uow.OnCompleted(() => { trace.Add("callback"); return Task.CompletedTask; });
        var error = await Assert.ThrowsAsync<AggregateException>(() => uow.CompleteAsync());
        Assert.Single(error.InnerExceptions);
        Assert.True(uow.IsCompleted);
        Assert.Equal(0, tx.Rollbacks);
        Assert.Equal(new[] { "commit", "direct", "callback" }, trace);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    public async Task OutboxRequiresCapabilityAndEnlistedTransaction(bool transactional, bool capable, bool enlist)
    {
        var trace = new List<string>();
        await using var environment = new TestEnvironment(new BonUnitOfWorkEventPublisher([new Dispatcher(trace, capable)]));
        await using var uow = environment.Manager.Begin(isTransactional: transactional);
        if (enlist) uow.AddTransactionApi("tx", new TransactionApi(trace));
        uow.EnqueueDistributedEvent("outbox");
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.CompleteAsync());
        Assert.False(uow.IsCompleted);
        Assert.DoesNotContain("commit", trace);
    }

    private sealed class Dispatcher(List<string> trace, bool supportsOutbox) : IBonUnitOfWorkEventDispatcher
    {
        public bool SupportsTransactionalOutbox => supportsOutbox;
        public bool Fail { get; init; }
        public bool CanDispatch(UnitOfWorkEventRecord record, BonUnitOfWorkEventChannel channel)
            => channel == BonUnitOfWorkEventChannel.Distributed && record.UseOutbox == supportsOutbox;

        public Task DispatchAsync(UnitOfWorkEventRecord record, BonUnitOfWorkEventChannel channel,
            CancellationToken cancellationToken = default)
        {
            trace.Add((string)record.EventData);
            if (Fail) throw new IOException("delivery");
            return Task.CompletedTask;
        }
    }
}
