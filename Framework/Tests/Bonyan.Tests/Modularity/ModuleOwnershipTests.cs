using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.Tests.Modularity;

public sealed class ModuleOwnershipTests
{
    [Fact]
    public async Task StandaloneDisposalStopsAndDisposesOwnedModulesInReverseOrder()
    {
        var trace = new Trace();
        var services = new ServiceCollection();
        services.AddSingleton(trace);
        var app = new BonModularityApplication<OwnedRoot>(services, "owned", "Owned");
        await app.InitializeModulesAsync(app.ServiceProvider);
        await app.DisposeAsync();
        await app.DisposeAsync();
        Assert.Equal(new[] { "stop:root", "stop:dependency", "dispose:root", "dispose:dependency" }, trace.Events);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => app.InitializeModulesAsync(app.ServiceProvider));
    }

    [Fact]
    public async Task CallerSuppliedModuleIsNotDisposedByStandaloneApplication()
    {
        var trace = new Trace();
        var supplied = new OwnedDependency(trace);
        var services = new ServiceCollection();
        services.AddSingleton(trace);
        services.AddSingleton(supplied);
        await using (var app = new BonModularityApplication<OwnedRoot>(services, "external", "External"))
        {
            Assert.Same(supplied, app.ServiceProvider.GetRequiredService<OwnedDependency>());
            await app.InitializeModulesAsync(app.ServiceProvider);
        }

        Assert.DoesNotContain("dispose:dependency", trace.Events);
        supplied.Dispose();
        Assert.Equal(1, trace.Events.Count(x => x == "dispose:dependency"));
    }

    [Fact]
    public void ConfigurationFailureDisposesOnlyCreatedModules()
    {
        var trace = new Trace();
        var supplied = new OwnedDependency(trace);
        var services = new ServiceCollection();
        services.AddSingleton(trace);
        services.AddSingleton(supplied);
        var original = services.ToArray();
        Assert.Throws<ModulePhaseException>(() =>
            new BonModularityApplication<BrokenRoot>(services, "broken", "Broken"));
        Assert.Equal(new[] { "dispose:broken" }, trace.Events);
        Assert.Equal(original, services.ToArray());
        supplied.Dispose();
    }

    [Fact]
    public void DiscoveryFailureDisposesAlreadyConstructedRoot()
    {
        var trace = new Trace();
        var services = new ServiceCollection();
        services.AddSingleton(trace);
        Assert.Throws<InvalidOperationException>(() =>
            new BonModularityApplication<MissingDependencyRoot>(services, "bad-dependency", "Bad dependency"));
        Assert.Equal(new[] { "dispose:missing-root" }, trace.Events);
    }

    public sealed class Trace { public List<string> Events { get; } = []; }
    public sealed class OwnedDependency(Trace trace) : BonModule
    {
        public override ValueTask OnShutdownAsync(BonShutdownContext context, CancellationToken cancellationToken = default)
        { trace.Events.Add("stop:dependency"); return ValueTask.CompletedTask; }
        protected override void Dispose(bool disposing)
        { if (disposing) trace.Events.Add("dispose:dependency"); base.Dispose(disposing); }
    }

    [DependsOn(typeof(OwnedDependency))]
    public sealed class OwnedRoot(Trace trace) : BonModule
    {
        public override ValueTask OnShutdownAsync(BonShutdownContext context, CancellationToken cancellationToken = default)
        { trace.Events.Add("stop:root"); return ValueTask.CompletedTask; }
        protected override void Dispose(bool disposing)
        { if (disposing) trace.Events.Add("dispose:root"); base.Dispose(disposing); }
    }

    [DependsOn(typeof(OwnedDependency))]
    public sealed class BrokenRoot(Trace trace) : BonModule
    {
        public override ValueTask OnConfigureAsync(BonConfigurationContext context, CancellationToken cancellationToken = default)
            => throw new FormatException("Broken configuration.");
        protected override void Dispose(bool disposing)
        { if (disposing) trace.Events.Add("dispose:broken"); base.Dispose(disposing); }
    }

    public sealed class Unregistered;
    public sealed class MissingDependency(Unregistered _) : BonModule;

    [DependsOn(typeof(MissingDependency))]
    public sealed class MissingDependencyRoot(Trace trace) : BonModule
    {
        protected override void Dispose(bool disposing)
        { if (disposing) trace.Events.Add("dispose:missing-root"); base.Dispose(disposing); }
    }
}
