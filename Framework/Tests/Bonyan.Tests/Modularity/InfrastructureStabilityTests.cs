using Bonyan.DependencyInjection.ServiceProvider;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Bonyan.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.Tests.Modularity;

public class InfrastructureStabilityTests
{
    [Fact]
    public void OptionalAndRequiredKeyedResolutionRespectMissingKeysAndCache()
    {
        var services = new ServiceCollection();
        services.AddTransient<Marker>();
        services.AddKeyedTransient<Marker>("a");
        services.AddKeyedTransient<Marker>("b");
        using var provider = services.BuildServiceProvider();
        var cached = new BonLazyServiceProvider(provider);
        Assert.Null(cached.GetKeyedService(typeof(Marker), "missing"));
        Assert.Throws<InvalidOperationException>(() => cached.GetRequiredKeyedService(typeof(Marker), "missing"));
        var a = cached.GetRequiredKeyedService<Marker>("a");
        Assert.Same(a, cached.GetKeyedService<Marker>("a"));
        Assert.NotSame(a, cached.GetRequiredKeyedService<Marker>("b"));
        Assert.Same(cached.GetService<Marker>(), cached.GetKeyedService<Marker>(null));
        Assert.NotSame(a, cached.GetService<Marker>());
    }

    [Fact]
    public async Task CachedOptionalMissAllowsExactlyOneFallbackFactory()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();
        var cached = new BonLazyServiceProvider(provider);
        Assert.Null(cached.GetService(typeof(Marker)));
        var calls = 0;
        var results = await Task.WhenAll(Enumerable.Range(0, 64).Select(_ => Task.Run(() =>
            cached.GetService<Marker>(_ =>
            {
                Interlocked.Increment(ref calls);
                return new Marker();
            }))));
        Assert.Equal(1, calls);
        Assert.All(results, result => Assert.Same(results[0], result));
        Assert.Same(results[0], cached.GetService<Marker>());
    }

    [Fact]
    public void EmptyEarlyDiscoveryDoesNotPoisonAssemblyOrTypeCache()
    {
        var container = new Container();
        var assemblies = new AssemblyFinder(container);
        var types = new TypeFinder(assemblies);
        Assert.Empty(assemblies.Assemblies);
        Assert.Empty(types.Types);
        container.Modules = [new BonModuleDescriptor(typeof(DiscoveryModule), new DiscoveryModule(), true, "test")];
        Assert.Contains(typeof(DiscoveryModule).Assembly, assemblies.Assemblies);
        Assert.Contains(typeof(DiscoveryModule), types.Types);
    }

    public sealed class Marker { }
    public sealed class DiscoveryModule : BonModule { }
    private sealed class Container : IBonModuleContainer
    {
        public IReadOnlyList<BonModuleDescriptor> Modules { get; set; } = [];
    }
}
