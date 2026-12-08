using System.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bonyan.UnitOfWork.Tests;

public sealed class ResourceCoverageTests
{
    [Fact]
    public async Task UninitializedAndTerminalStatesRejectInvalidTransitions()
    {
        await using var environment = new TestEnvironment();
        var owner = new BonUnitOfWork(environment.Services, new NullUnitOfWorkEventPublisher(), Options.Create(new BonUnitOfWorkDefaultOptions()));
        Assert.False(BonUnitOfWork.EnableObsoleteDbContextCreationWarning);
        Assert.Throws<InvalidOperationException>(() => owner.Options);
        Assert.Throws<InvalidOperationException>(() => owner.SetOuter(owner));
        Assert.Throws<InvalidOperationException>(() => owner.FindDatabaseApi("missing"));
        owner.Reserve("test");
        Assert.Throws<InvalidOperationException>(() => owner.Reserve("again"));
        Assert.Throws<InvalidOperationException>(() => owner.SetOuter(null));
        owner.Initialize(new());
        Assert.Throws<InvalidOperationException>(() => owner.Initialize(new()));
        Assert.Contains("Active", owner.ToString());
        Assert.Null(owner.FindDatabaseApi("missing"));
        Assert.Null(owner.FindTransactionApi("missing"));
        Assert.Equal("created", owner.GetOrAddItem("key", _ => "created"));
        await owner.CompleteAsync();
        owner.MarkRollbackOnly();
        Assert.False(owner.IsRollbackOnly);
        await owner.DisposeAsync();
        owner.Dispose();
        Assert.Throws<ObjectDisposedException>(() => owner.MarkRollbackOnly());
    }

    [Fact]
    public async Task ReservedParticipationAndChildDiagnosticsDelegateToOwner()
    {
        await using var environment = new TestEnvironment();
        await using var owner = environment.Manager.Reserve("test");
        await using var reservation = environment.Manager.Reserve("test");
        Assert.True(reservation.IsReserved);
        Assert.Equal("test", reservation.ReservationName);
        environment.Manager.BeginReserved("test");
        Assert.False(reservation.IsReserved);
        Assert.Throws<InvalidOperationException>(() => reservation.Reserve("other"));
        Assert.Throws<InvalidOperationException>(() => reservation.Initialize(new()));
        Assert.Throws<InvalidOperationException>(() => reservation.SetOuter(null));
        Assert.Equal(owner.State, reservation.State);
        Assert.Equal(owner.Options.IsTransactional, reservation.Options.IsTransactional);
        Assert.Same(owner.Outer, reservation.Outer);
        Assert.Equal(owner.CleanupErrors, reservation.CleanupErrors);
        var failed = false;
        EventHandler<UnitOfWorkFailedEventArgs> onFailed = (_, args) =>
        {
            failed = true;
            Assert.Same(owner, args.BonUnitOfWork);
            Assert.True(args.IsRolledback);
            Assert.Null(args.Exception);
        };
        EventHandler<UnitOfWorkEventArgs> disposed = (_, _) => throw new Exception("removed");
        reservation.Failed += onFailed;
        reservation.Disposed += disposed;
        reservation.Disposed -= disposed;
        reservation.AddDatabaseApi("db", new DatabaseApi([]));
        reservation.EnqueueLocalEvent("ignored");
        reservation.EnqueueDistributedEvent("ignored");
        reservation.MarkRollbackOnly();
        Assert.True(reservation.IsRollbackOnly);
        await Assert.ThrowsAsync<InvalidOperationException>(() => reservation.CompleteAsync());
        reservation.Dispose();
        reservation.Dispose();
        Assert.True(reservation.IsDisposed);
        Assert.Throws<ObjectDisposedException>(() => reservation.FindDatabaseApi("db"));
        await owner.DisposeAsync();
        Assert.True(failed);
        reservation.Failed -= onFailed;
    }

    [Fact]
    public async Task InvalidIsolationAndMissingReservationFailClosed()
    {
        await using var environment = new TestEnvironment();
        Assert.Throws<ArgumentOutOfRangeException>(() => environment.Manager.Begin(new(true, (IsolationLevel)999)));
        Assert.Throws<InvalidOperationException>(() => environment.Manager.BeginReserved("missing"));
        await using var owner = environment.Manager.Reserve("r");
        await using (var child = environment.Manager.Begin(new(true, IsolationLevel.Serializable)))
        {
            Assert.True(child.Options.IsTransactional);
            await child.CompleteAsync();
        }
        Assert.Throws<InvalidOperationException>(() => environment.Manager.Begin(new(true, IsolationLevel.ReadCommitted)));
        await owner.CompleteAsync();
    }

    [Fact]
    public async Task DisposalPreservesRollbackAndTransactionCleanupFailures()
    {
        await using var environment = new TestEnvironment();
        var owner = environment.Manager.Begin(isTransactional: true);
        owner.AddTransactionApi("tx", new FailingCleanup());
        await owner.DisposeAsync();
        Assert.Equal(BonUnitOfWorkState.Faulted, owner.State);
        Assert.Collection(owner.CleanupErrors, error => Assert.IsType<AggregateException>(error), error => Assert.IsType<IOException>(error));
    }

    [Fact]
    public async Task SyncFactoryFailureMarksOwnerRollbackOnly()
    {
        await using var environment = new TestEnvironment();
        await using var owner = environment.Manager.Begin();
        Assert.Throws<InvalidOperationException>(() => owner.GetOrAddDatabaseApi("null", () => null!));
        Assert.True(owner.IsRollbackOnly);
    }

    [Fact]
    public async Task TransactionFactoryAndDuplicateRegistrationAreValidated()
    {
        await using var environment = new TestEnvironment();
        await using var owner = environment.Manager.Begin(new(true) { AllowMultipleTransactions = true });
        var transaction = new TransactionApi([]);
        Assert.Same(transaction, owner.GetOrAddTransactionApi("tx", () => transaction));
        Assert.Throws<InvalidOperationException>(() => owner.AddTransactionApi("duplicate", transaction));
        Assert.Throws<InvalidOperationException>(() => owner.GetOrAddTransactionApi("null", () => null!));
        await using var child = environment.Manager.Begin();
        child.AddTransactionApi("another", new TransactionApi([]));
        await child.CompleteAsync();
        await owner.CompleteAsync();
    }

    private sealed class FailingCleanup : IBonTransactionApi
    {
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RollbackAsync(CancellationToken cancellationToken = default) => Task.FromException(new IOException("rollback"));
        public void Dispose() => throw new IOException("dispose");
    }
}
