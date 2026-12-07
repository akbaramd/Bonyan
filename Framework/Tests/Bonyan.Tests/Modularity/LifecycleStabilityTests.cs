using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.Tests.Modularity;

public class LifecycleStabilityTests
{
    [Fact]
    public async Task ConcurrentInitializationAndShutdownRunOnceInDependencyOrder()
    {
        var trace = new LifecycleTrace();
        var services = new ServiceCollection();
        services.AddSingleton(trace);
        var app = new BonModularityApplication<Root>(services, "lifecycle", "Lifecycle");
        using var provider = (IDisposable)app.ServiceProvider;
        var first = app.InitializeModulesAsync(app.ServiceProvider);
        await trace.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var second = app.InitializeModulesAsync(app.ServiceProvider);
        Assert.False(second.IsCompleted);
        trace.Release.TrySetResult();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10));
        await Task.WhenAll(app.ShutdownModulesAsync(), app.ShutdownModulesAsync());
        Assert.Equal(new[]
        {
            "pre:dependency", "pre:root", "init:dependency", "init:root",
            "post:dependency", "post:root", "stop:root", "stop:dependency"
        }, trace.Events);
        await Assert.ThrowsAsync<InvalidOperationException>(() => app.InitializeModulesAsync(app.ServiceProvider));
    }

    [Fact]
    public async Task FailedInitializationRollsBackAndPreservesOriginalError()
    {
        var trace = new LifecycleTrace { FailInitialization = true, FailShutdown = true };
        trace.Release.TrySetResult();
        var services = new ServiceCollection();
        services.AddSingleton(trace);
        var app = new BonModularityApplication<Root>(services, "rollback", "Rollback");
        using var provider = (IDisposable)app.ServiceProvider;
        var failure = await Assert.ThrowsAsync<ModulePhaseException>(() => app.InitializeModulesAsync(app.ServiceProvider));
        Assert.Equal("Initialize", failure.PhaseName);
        Assert.Equal(typeof(Root), failure.ModuleType);
        Assert.IsType<FormatException>(failure.InnerException);
        var cleanup = Assert.IsType<AggregateException>(failure.Data["Bonyan.ModuleShutdownErrors"]);
        Assert.Equal("Shutdown", Assert.IsType<ModulePhaseException>(Assert.Single(cleanup.InnerExceptions)).PhaseName);
        Assert.Equal(new[] { "stop:root", "stop:dependency" }, trace.Events.Where(x => x.StartsWith("stop:")));
        await app.ShutdownModulesAsync();
        Assert.Equal(2, trace.Events.Count(x => x.StartsWith("stop:")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => app.InitializeModulesAsync(app.ServiceProvider));
    }

    [Fact]
    public async Task CancellationDuringInitializationStillCleansUp()
    {
        var trace = new LifecycleTrace();
        var services = new ServiceCollection();
        services.AddSingleton(trace);
        var app = new BonModularityApplication<Root>(services, "cancel", "Cancel");
        using var provider = (IDisposable)app.ServiceProvider;
        using var cts = new CancellationTokenSource();
        var startup = app.InitializeModulesAsync(app.ServiceProvider, cts.Token);
        await trace.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => startup);
        Assert.Equal(new[] { "stop:root", "stop:dependency" }, trace.Events.Where(x => x.StartsWith("stop:")));
        Assert.False(trace.CleanupTokenWasCanceled);
    }

    [Fact]
    public async Task ShutdownContinuesAfterModuleFailure()
    {
        var trace = new LifecycleTrace { FailShutdown = true };
        trace.Release.TrySetResult();
        var services = new ServiceCollection();
        services.AddSingleton(trace);
        var app = new BonModularityApplication<Root>(services, "stop", "Stop");
        using var provider = (IDisposable)app.ServiceProvider;
        await app.InitializeModulesAsync(app.ServiceProvider);
        var error = await Assert.ThrowsAsync<ModulePhaseException>(() => app.ShutdownModulesAsync());
        Assert.Equal(typeof(Root), error.ModuleType);
        Assert.Equal("Shutdown", error.PhaseName);
        Assert.Equal(new[] { "stop:root", "stop:dependency" }, trace.Events.Where(x => x.StartsWith("stop:")));
        await app.ShutdownModulesAsync();
        Assert.Equal(2, trace.Events.Count(x => x.StartsWith("stop:")));
    }

    [Fact]
    public void ConfigurationFailureRestoresOriginalRegistrations()
    {
        var services = new ServiceCollection();
        services.AddSingleton(new LifecycleTrace());
        var original = services.ToArray();
        var error = Assert.Throws<ModulePhaseException>(() =>
            new BonModularityApplication<BrokenConfiguration>(services, "broken", "Broken"));
        Assert.Equal("Configure", error.PhaseName);
        Assert.Equal(original, services.ToArray());
        var app = new BonModularityApplication<Dependency>(services, "retry", "Retry");
        using var provider = (IDisposable)app.ServiceProvider;
        Assert.Single(app.Modules);
    }

    [Fact]
    public async Task RejectsDifferentRuntimeProviderWithoutCorruptingLifecycle()
    {
        var trace = new LifecycleTrace();
        var services = new ServiceCollection();
        services.AddSingleton(trace);
        var app = new BonModularityApplication<Dependency>(services, "provider", "Provider");
        using var provider = (IDisposable)app.ServiceProvider;
        using var other = new ServiceCollection().BuildServiceProvider();
        await Assert.ThrowsAsync<InvalidOperationException>(() => app.InitializeModulesAsync(other));
        await app.InitializeModulesAsync(app.ServiceProvider);
        await app.ShutdownModulesAsync();
        Assert.Equal(new[] { "pre:dependency", "init:dependency", "post:dependency", "stop:dependency" }, trace.Events);
    }

    public sealed class LifecycleTrace
    {
        public List<string> Events { get; } = new();
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool FailInitialization { get; init; }
        public bool FailShutdown { get; init; }
        public bool CleanupTokenWasCanceled { get; set; }
    }

    public sealed class Dependency(LifecycleTrace trace) : BonModule
    {
        public override ValueTask OnPreInitializeAsync(BonInitializedContext context, CancellationToken cancellationToken = default)
        { trace.Events.Add("pre:dependency"); return ValueTask.CompletedTask; }
        public override ValueTask OnInitializeAsync(BonInitializedContext context, CancellationToken cancellationToken = default)
        { trace.Events.Add("init:dependency"); return ValueTask.CompletedTask; }
        public override ValueTask OnPostInitializeAsync(BonInitializedContext context, CancellationToken cancellationToken = default)
        { trace.Events.Add("post:dependency"); return ValueTask.CompletedTask; }
        public override ValueTask OnShutdownAsync(BonShutdownContext context, CancellationToken cancellationToken = default)
        { trace.Events.Add("stop:dependency"); return ValueTask.CompletedTask; }
    }

    [DependsOn(typeof(Dependency))]
    public sealed class Root(LifecycleTrace trace) : BonModule
    {
        public override ValueTask OnPreInitializeAsync(BonInitializedContext context, CancellationToken cancellationToken = default)
        { trace.Events.Add("pre:root"); return ValueTask.CompletedTask; }
        public override async ValueTask OnInitializeAsync(BonInitializedContext context, CancellationToken cancellationToken = default)
        {
            trace.Events.Add("init:root");
            trace.Entered.TrySetResult();
            await trace.Release.Task.WaitAsync(cancellationToken);
            if (trace.FailInitialization) throw new FormatException("Startup failed.");
        }
        public override ValueTask OnPostInitializeAsync(BonInitializedContext context, CancellationToken cancellationToken = default)
        { trace.Events.Add("post:root"); return ValueTask.CompletedTask; }
        public override ValueTask OnShutdownAsync(BonShutdownContext context, CancellationToken cancellationToken = default)
        {
            trace.Events.Add("stop:root");
            trace.CleanupTokenWasCanceled = cancellationToken.IsCancellationRequested;
            if (trace.FailShutdown) throw new InvalidOperationException("Cleanup failed.");
            return ValueTask.CompletedTask;
        }
    }

    public sealed class BrokenConfiguration : BonModule
    {
        public override ValueTask OnConfigureAsync(BonConfigurationContext context, CancellationToken cancellationToken = default)
        {
            context.Services.AddSingleton(new object());
            throw new FormatException("Configuration failed.");
        }
    }
}
