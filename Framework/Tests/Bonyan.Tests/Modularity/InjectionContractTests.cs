using Autofac;
using Bonyan.Autofac;
using Bonyan.DependencyInjection.Events;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.Tests.Modularity;

public sealed class InjectionContractTests
{
    [Fact]
    public void AutofacPreservesExplicitPropertyValuesAndDisabledProperties()
    {
        var services = new ServiceCollection();
        var descriptor = new BonModuleDescriptor(typeof(Root), new Root(), true, "test");
        services.AddSingleton<IModuleContainer>(new ModuleContainer(descriptor));
        var resource = new Resource();
        services.AddSingleton(resource);
        services.AddTransient<Target>();
        var factory = new AbpAutofacServiceProviderFactory(new ContainerBuilder());
        var provider = factory.CreateServiceProvider(factory.CreateBuilder(services));
        using ((IDisposable)provider)
        {
            var target = provider.GetRequiredService<Target>();
            Assert.Same(resource, target.Injected);
            Assert.NotSame(resource, target.Preset);
            Assert.Null(target.Disabled);
        }
    }

    [Fact]
    public void ActivationCallbacksMatchKeyedAndUnkeyedDescriptorsCorrectly()
    {
        var actions = new BonServiceActivatedActionList();
        var unkeyed = ServiceDescriptor.Transient<Resource, Resource>();
        var keyed = ServiceDescriptor.KeyedTransient<Resource, Resource>("key");
        Action<IOnServiceActivatedContext> exact = _ => { };
        Action<IOnServiceActivatedContext> any = _ => { };
        actions.Add(unkeyed, exact);
        actions.Add<Resource>(any);
        Assert.Equal(new[] { exact, any }, actions.GetActions(unkeyed));
        Assert.Same(any, Assert.Single(actions.GetActions(keyed)));
        actions.Add(keyed, exact);
        Assert.Equal(new[] { any, exact }, actions.GetActions(keyed));
    }

    public sealed class Root : BonModule;
    public sealed class Resource;
    public sealed class Target
    {
        public Resource? Injected { get; set; }
        public Resource Preset { get; set; } = new();
        [DisablePropertyInjection]
        public Resource? Disabled { get; set; }
    }

    private sealed class ModuleContainer(BonModuleDescriptor descriptor) : IModuleContainer
    {
        public IReadOnlyList<BonModuleDescriptor> Modules { get; } = [descriptor];
    }
}
