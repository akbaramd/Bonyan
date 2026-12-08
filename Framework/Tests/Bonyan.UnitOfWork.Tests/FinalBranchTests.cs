using Microsoft.Extensions.Options;

namespace Bonyan.UnitOfWork.Tests;

public sealed class FinalBranchTests
{
    [Fact]
    public void InternalParticipationRequiresOwner()
    {
        Assert.Throws<ArgumentNullException>(() => new BonChildUnitOfWork(null!));
        Assert.False(BonUnitOfWorkHelper.IsUnitOfWorkMethod(typeof(IPlain).GetMethod(nameof(IPlain.Run))!, out _));
    }

    [Fact]
    public async Task CancellingQueuedFactoryDoesNotReleaseAnotherFactorySemaphore()
    {
        await using var environment = new TestEnvironment();
        await using var owner = environment.Manager.Begin();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = owner.GetOrAddDatabaseApiAsync("first", async _ =>
        {
            entered.SetResult();
            await release.Task;
            return new DatabaseApi([]);
        });
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        using var cancellation = new CancellationTokenSource();
        var second = owner.GetOrAddDatabaseApiAsync("second", _ => throw new InvalidOperationException("cancelled factory must not run"), cancellation.Token);
        try
        {
            await cancellation.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
            Assert.True(owner.IsRollbackOnly);
        }
        finally { release.SetResult(); }
        await Assert.ThrowsAsync<InvalidOperationException>(() => first);
        Assert.Empty(((BonUnitOfWork)owner).GetAllActiveDatabaseApis());
    }

    [Fact]
    public async Task ThrowingFailureHookStillRunsDisposalFinally()
    {
        await using var environment = new TestEnvironment();
        var owner = new ThrowingFailureHook(environment.Services);
        owner.Initialize(new());
        var disposed = false;
        owner.Disposed += (_, _) => disposed = true;
        await Assert.ThrowsAsync<IOException>(() => owner.DisposeAsync().AsTask());
        Assert.True(owner.IsDisposed);
        Assert.True(disposed);
        Assert.Empty(owner.Items);
    }

    private interface IPlain { void Run(); }
    private sealed class ThrowingFailureHook(IServiceProvider services)
        : BonUnitOfWork(services, new NullUnitOfWorkEventPublisher(), Microsoft.Extensions.Options.Options.Create(new BonUnitOfWorkDefaultOptions()))
    {
        protected override void OnFailed() => throw new IOException("custom failure hook");
    }
}
