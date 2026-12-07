using Bonyan.Castle.DynamicProxy;
using Bonyan.DependencyInjection.Interception;
using Castle.DynamicProxy;

namespace Bonyan.Tests.Modularity;

public sealed class InterceptionStabilityTests
{
    [Fact]
    public async Task ValueTaskInterceptionWaitsForCompletionAndPreservesResult()
    {
        var interceptor = new RecordingInterceptor();
        var target = new Target();
        var proxy = new ProxyGenerator().CreateInterfaceProxyWithTarget<IService>(
            target, new BonAsyncDeterminationInterceptor<RecordingInterceptor>(interceptor));

        var pending = proxy.GetValueAsync();
        Assert.False(pending.IsCompleted);
        Assert.Equal(new[] { "before" }, interceptor.Events);
        target.Release.TrySetResult(21);
        Assert.Equal(42, await pending);
        Assert.Equal(new[] { "before", "after" }, interceptor.Events);
    }

    [Fact]
    public async Task NonGenericValueTaskPreservesAsynchronousException()
    {
        var interceptor = new RecordingInterceptor();
        var target = new Target();
        var proxy = new ProxyGenerator().CreateInterfaceProxyWithTarget<IService>(
            target, new BonAsyncDeterminationInterceptor<RecordingInterceptor>(interceptor));
        var pending = proxy.FailAsync();
        Assert.False(pending.IsCompleted);
        target.Release.TrySetResult(1);
        await Assert.ThrowsAsync<FormatException>(() => pending.AsTask());
        Assert.Equal(new[] { "before" }, interceptor.Events);
    }

    [Fact]
    public async Task TaskAndSynchronousInterceptionStillPreserveResults()
    {
        var interceptor = new RecordingInterceptor();
        var target = new Target();
        var proxy = new ProxyGenerator().CreateInterfaceProxyWithTarget<IService>(
            target, new BonAsyncDeterminationInterceptor<RecordingInterceptor>(interceptor));
        Assert.Equal(6, proxy.GetSync());
        Assert.Equal(8, await proxy.GetTaskAsync());
        Assert.Equal(new[] { "before", "after", "before", "after" }, interceptor.Events);
    }

    public interface IService
    {
        int GetSync();
        Task<int> GetTaskAsync();
        ValueTask<int> GetValueAsync();
        ValueTask FailAsync();
    }

    public sealed class Target : IService
    {
        public TaskCompletionSource<int> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int GetSync() => 3;
        public Task<int> GetTaskAsync() => Task.FromResult(4);
        public async ValueTask<int> GetValueAsync() => await Release.Task;
        public async ValueTask FailAsync()
        { await Release.Task; throw new FormatException("target failure"); }
    }

    public sealed class RecordingInterceptor : IBonInterceptor
    {
        public List<string> Events { get; } = [];
        public async Task InterceptAsync(IBonMethodInvocation invocation)
        {
            Events.Add("before");
            await invocation.ProceedAsync();
            if (invocation.ReturnValue is int value)
                invocation.ReturnValue = value * 2;
            Events.Add("after");
        }
    }
}
