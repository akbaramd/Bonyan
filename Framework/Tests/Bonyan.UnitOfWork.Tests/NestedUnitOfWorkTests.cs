namespace Bonyan.UnitOfWork.Tests;

public sealed class NestedUnitOfWorkTests
{
    [Fact]
    public async Task JoiningSharesResourcesAndChildCompletionDoesNotCommit()
    {
        await using var environment = new TestEnvironment();
        await using var parent = environment.Manager.Begin(isTransactional: true);
        var tx = new TransactionApi([]);
        parent.AddTransactionApi("tx", tx);
        await using (var child = environment.Manager.Begin())
        {
            Assert.Equal(parent.Id, child.Id);
            Assert.Same(parent.ServiceProvider, child.ServiceProvider);
            Assert.Same(tx, child.FindTransactionApi("tx"));
            await child.CompleteAsync();
            Assert.Equal(0, tx.Commits);
        }
        Assert.Same(parent, environment.Manager.Current);
        await parent.CompleteAsync();
        Assert.Equal(1, tx.Commits);
    }

    [Fact]
    public async Task AbandonedChildMarksParentRollbackOnly()
    {
        await using var environment = new TestEnvironment();
        await using var parent = environment.Manager.Begin(isTransactional: true);
        var tx = new TransactionApi([]);
        parent.AddTransactionApi("tx", tx);
        await using (var child = environment.Manager.Begin()) { }
        Assert.True(parent.IsRollbackOnly);
        await Assert.ThrowsAsync<InvalidOperationException>(() => parent.CompleteAsync());
        Assert.Equal(0, tx.Commits);
        Assert.Equal(1, tx.Rollbacks);
    }

    [Fact]
    public async Task ExplicitChildRollbackDoesNotDestroyParentResourcesPrematurely()
    {
        await using var environment = new TestEnvironment();
        await using var parent = environment.Manager.Begin(isTransactional: true);
        var tx = new TransactionApi([]);
        parent.AddTransactionApi("tx", tx);
        await using (var child = environment.Manager.Begin())
        {
            await child.RollbackAsync();
            Assert.True(parent.IsRollbackOnly);
            Assert.Equal(0, tx.Rollbacks);
        }
        await parent.RollbackAsync();
        Assert.Equal(1, tx.Rollbacks);
    }

    [Fact]
    public async Task ParentCannotCommitBeforeChildHasFinished()
    {
        await using var environment = new TestEnvironment();
        await using var parent = environment.Manager.Begin();
        await using (var child = environment.Manager.Begin())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => parent.CompleteAsync());
            await child.CompleteAsync();
        }
        await parent.CompleteAsync();
        Assert.True(parent.IsCompleted);
    }

    [Fact]
    public async Task RequiresNewHasIndependentScopeAndRestoresOuterAfterDisposal()
    {
        await using var environment = new TestEnvironment();
        await using var parent = environment.Manager.Begin(isTransactional: true);
        var parentTx = new TransactionApi([]);
        parent.AddTransactionApi("tx", parentTx);
        var childTx = new TransactionApi([]);
        await using (var child = environment.Manager.Begin(requiresNew: true, isTransactional: true))
        {
            Assert.NotEqual(parent.Id, child.Id);
            Assert.NotSame(parent.ServiceProvider, child.ServiceProvider);
            Assert.Same(parent, child.Outer);
            child.AddTransactionApi("tx", childTx);
            Assert.Same(child, environment.Manager.Current);
            await child.CompleteAsync();
            Assert.Null(environment.Manager.Current);
        }
        Assert.Same(parent, environment.Manager.Current);
        await parent.RollbackAsync();
        Assert.Equal(1, childTx.Commits);
        Assert.Equal(0, childTx.Rollbacks);
        Assert.Equal(1, parentTx.Rollbacks);
    }

    [Fact]
    public async Task ReservationIsInitializedOnceAndUnusedReservationCanComplete()
    {
        await using var environment = new TestEnvironment();
        await using (var unused = environment.Manager.Reserve("unused"))
        {
            Assert.Null(environment.Manager.Current);
            await unused.CompleteAsync();
            Assert.True(unused.IsCompleted);
        }
        await using var reserved = environment.Manager.Reserve("request");
        Assert.False(environment.Manager.TryBeginReserved("other"));
        Assert.True(environment.Manager.TryBeginReserved("request", new(true)));
        Assert.False(environment.Manager.TryBeginReserved("request", new(true)));
        Assert.Same(reserved, environment.Manager.Current);
        await using (var child = environment.Manager.Begin()) await child.CompleteAsync();
        await reserved.CompleteAsync();
    }

    [Fact]
    public async Task ReservationCannotBeInitializedThroughAnIndependentInnerScope()
    {
        await using var environment = new TestEnvironment();
        await using var reserved = environment.Manager.Reserve("request");
        await using (var inner = environment.Manager.Begin(requiresNew: true))
        {
            Assert.False(environment.Manager.TryBeginReserved("request", new()));
            Assert.True(reserved.IsReserved);
            await inner.CompleteAsync();
        }
        Assert.True(environment.Manager.TryBeginReserved("request", new()));
        await reserved.CompleteAsync();
    }

    [Fact]
    public async Task IncompatibleNestedTransactionPolicyIsRejected()
    {
        await using var environment = new TestEnvironment();
        await using var read = environment.Manager.Begin();
        Assert.Throws<InvalidOperationException>(() => environment.Manager.Begin(isTransactional: true));
        Assert.False(read.IsRollbackOnly);
        await read.CompleteAsync();
    }

    [Fact]
    public async Task IndependentExecutionFlowsDoNotShareAmbientOwners()
    {
        await using var environment = new TestEnvironment();
        var ids = await Task.WhenAll(Enumerable.Range(0, 32).Select(async _ =>
        {
            await Task.Yield();
            await using var uow = environment.Manager.Begin();
            await Task.Yield();
            Assert.Same(uow, environment.Manager.Current);
            await uow.CompleteAsync();
            return uow.Id;
        }));
        Assert.Equal(32, ids.Distinct().Count());
        Assert.Null(environment.Manager.Current);
    }
}