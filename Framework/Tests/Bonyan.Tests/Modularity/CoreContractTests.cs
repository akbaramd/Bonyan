using System.Reflection;
using Autofac;
using Autofac.Extensions.DependencyInjection;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Bonyan.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.Tests.Modularity;

public sealed class CoreContractTests
{
    [Fact]
    public void MetadataOwnsImmutableDeduplicatedSnapshots()
    {
        var dependencies = new List<Type> { typeof(Dependency), typeof(Dependency) };
        var assemblies = new List<Assembly> { typeof(Root).Assembly, typeof(Root).Assembly };
        var metadata = new ModuleMetadata(typeof(Root), dependencies, assemblies);
        dependencies.Clear();
        assemblies.Clear();

        Assert.Equal(typeof(Dependency), Assert.Single(metadata.Dependencies));
        Assert.Same(typeof(Root).Assembly, Assert.Single(metadata.Assemblies));
        Assert.Throws<NotSupportedException>(() => ((IList<Type>)metadata.Dependencies).Clear());
    }

    [Fact]
    public void DescriptorsRejectSelfDependencyByTypeAndDeduplicateEdges()
    {
        var root = Descriptor<Root>();
        root.AddDependency(Descriptor<Dependency>());
        root.AddDependency(Descriptor<Dependency>());
        Assert.Single(root.Dependencies);
        Assert.True(root.HasDependency(Descriptor<Dependency>()));
        Assert.Throws<InvalidOperationException>(() => root.AddDependency(Descriptor<Root>()));

        var assemblies = root.AllAssemblies;
        assemblies[0] = typeof(string).Assembly;
        Assert.Contains(typeof(Root).Assembly, root.AllAssemblies);
    }

    [Fact]
    public void GraphKeepsRootBeforePluginsThatDependOnIt()
    {
        var root = Descriptor<Root>();
        var dependency = Descriptor<Dependency>();
        var plugin = Descriptor<Plugin>();
        root.AddDependency(dependency);
        plugin.AddDependency(root);
        var graph = new DependencyGraphBuilder();

        var sorted = graph.BuildAndSort([plugin, root, dependency], typeof(Root));
        Assert.Equal(new[] { typeof(Dependency), typeof(Root), typeof(Plugin) }, sorted.Select(m => m.ModuleType));
        Assert.Throws<ArgumentException>(() => graph.BuildAndSort([dependency], typeof(Root)));
    }

    [Fact]
    public void ServiceManagerIsVisibleDuringConfigurationAndRuntime()
    {
        var services = new ServiceCollection();
        var app = new BonModularityApplication<ManagerModule>(services, "manager", "Manager");
        using var provider = (IDisposable)app.ServiceProvider;
        var manager = app.ServiceProvider.GetRequiredService<BonServiceManager>();
        Assert.Equal("manager", manager.ServiceId);
        Assert.Same(manager, app.ServiceProvider.GetRequiredService<ManagerModule>().ConfiguredManager);
        Assert.Single(services.Where(d => d.ServiceType == typeof(BonServiceManager)));
    }

    [Fact]
    public async Task HealthRegistrySupportsConcurrentRegistrationAndSnapshotReads()
    {
        var manager = new BonServiceManager();
        await Task.WhenAll(Enumerable.Range(0, 100).Select(i => Task.Run(() =>
        {
            manager.RegisterFeatureHealth(i.ToString(), () => BonHealthStatus.Up);
            var snapshot = manager.GetFeatureHealthStatuses();
            Assert.All(snapshot.Values, status => Assert.Equal(BonHealthStatus.Up, status));
        })));
        Assert.Equal(100, manager.GetFeatureHealthStatuses().Count);

        manager.RegisterFeatureHealth("reentrant", () =>
        {
            manager.RegisterFeatureHealth("new", () => BonHealthStatus.Down);
            return BonHealthStatus.Up;
        });
        Assert.Equal(BonHealthStatus.Up, manager.GetFeatureHealthStatuses()["reentrant"]);
        Assert.Equal(BonHealthStatus.Down, manager.GetFeatureHealthStatuses()["new"]);
    }

    [Fact]
    public void SingletonLookupIgnoresKeyedRegistrationsAndRespectsLastRegistration()
    {
        var services = new ServiceCollection();
        var first = new Resource();
        var last = new Resource();
        services.AddSingleton(first);
        services.AddKeyedSingleton("key", new Resource());
        services.AddSingleton(last);
        Assert.Same(last, services.GetSingletonInstanceOrNull<Resource>());
        services.AddTransient<Resource>();
        Assert.Null(services.GetSingletonInstanceOrNull<Resource>());
    }

    [Fact]
    public void AutofacDoesNotDisposeCallerOwnedInstancesButDisposesFactoryInstances()
    {
        var external = new Resource();
        var keyedExternal = new Resource();
        var owned = new Resource();
        var services = new ServiceCollection();
        services.AddSingleton(external);
        services.AddKeyedSingleton("external", keyedExternal);
        services.AddKeyedSingleton<Resource>("owned", (_, _) => owned);

        services.AddSingleton<IModuleContainer>(new EmptyModuleContainer());
        var factory = new Bonyan.Autofac.AbpAutofacServiceProviderFactory(new ContainerBuilder());
        var builder = factory.CreateBuilder(services);
        var provider = factory.CreateServiceProvider(builder);
        using ((IDisposable)provider)
        {
            Assert.Same(external, provider.GetRequiredService<Resource>());
            Assert.Same(keyedExternal, provider.GetRequiredKeyedService<Resource>("external"));
            Assert.Same(owned, provider.GetRequiredKeyedService<Resource>("owned"));
        }
        Assert.Equal(0, external.DisposeCount);
        Assert.Equal(0, keyedExternal.DisposeCount);
        Assert.Equal(1, owned.DisposeCount);
    }

    [Fact]
    public void TypePluginSourceDoesNotExposeMutableInputsOrOutputs()
    {
        Type[] input = [typeof(Root), typeof(Root)];
        var source = new TypePlugInSource(input);
        input[0] = typeof(Plugin);
        var returned = source.GetModules();
        Assert.Equal(typeof(Root), Assert.Single(returned));
        returned[0] = typeof(Dependency);
        Assert.Equal(typeof(Root), Assert.Single(source.GetModules()));
    }

    private static BonModuleDescriptor Descriptor<T>() where T : BonModule, new()
        => new(typeof(T), new T(), true, "test");

    public sealed class Root : BonModule;
    public sealed class Dependency : BonModule;
    public sealed class Plugin : BonModule;

    public sealed class ManagerModule : BonModule
    {
        public BonServiceManager? ConfiguredManager { get; private set; }

        public override ValueTask OnConfigureAsync(BonConfigurationContext context, CancellationToken cancellationToken = default)
        {
            ConfiguredManager = context.GetRequiredService<BonServiceManager>();
            Assert.Same(context.ServiceManager, ConfiguredManager);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class EmptyModuleContainer : IModuleContainer
    {
        public IReadOnlyList<BonModuleDescriptor> Modules { get; } = [];
    }

    public sealed class Resource : IDisposable
    {
        public int DisposeCount { get; private set; }
        public void Dispose() => DisposeCount++;
    }
}
