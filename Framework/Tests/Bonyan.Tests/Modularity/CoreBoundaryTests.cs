using Bonyan.DependencyInjection.Common;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Bonyan.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.Tests.Modularity;

public class CoreBoundaryTests
{
    [Fact]
    public void CoreAssemblyHasNoAspNetCoreDependency()
    {
        Assert.DoesNotContain(typeof(BonModule).Assembly.GetReferencedAssemblies(),
            assembly => assembly.Name!.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)
                     || assembly.Name.StartsWith("Bonyan.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BootstrapRunsOnceAndUsesOneModuleInstance()
    {
        var calls = 0;
        var services = new ServiceCollection();
        var app = new BonModularityApplication<Root>(services, "test", "Test", context =>
        {
            calls++;
            context.Services.AddSingleton(new Marker());
            context.PlugInSources.AddTypes(typeof(Plugin));
        });
        using var provider = (IDisposable)app.ServiceProvider;
        Assert.Equal(1, calls);
        Assert.Single(services.Where(d => d.ServiceType == typeof(Marker)));
        Assert.Same(app, app.ServiceProvider.GetRequiredService<IBonModularityApplication>());
        Assert.Same(app.ServiceProvider, app.ServiceProvider.GetRequiredService<IBonObjectAccessor<IServiceProvider>>().Value);
        Assert.Equal(new[] { typeof(Dependency), typeof(Root), typeof(Plugin) }, app.Modules.Select(m => m.ModuleType));
        Assert.False(app.Modules[0].IsPluginModule);
        Assert.True(app.Modules[2].IsPluginModule);
        foreach (var module in app.Modules)
            Assert.Same(module.Instance, app.ServiceProvider.GetRequiredService(module.ModuleType));

        await app.InitializeModulesAsync(app.ServiceProvider);
        Assert.True(app.ServiceProvider.GetRequiredService<Root>().Initialized);
    }

    [Fact]
    public void AttributeDependenciesAreIncludedAndCyclesRejected()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            new BonModularityApplication<CycleA>(new ServiceCollection(), "cycle", "Cycle"));
        Assert.Contains("Circular", exception.Message);
    }

    [Fact]
    public async Task InitializationCancellationIsNotWrapped()
    {
        var app = new BonModularityApplication<CancelModule>(new ServiceCollection(), "cancel", "Cancel");
        using var provider = (IDisposable)app.ServiceProvider;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => app.InitializeModulesAsync(app.ServiceProvider));
    }

    [Fact]
    public async Task InitializationFailureIdentifiesPhaseAndModule()
    {
        var app = new BonModularityApplication<FailModule>(new ServiceCollection(), "fail", "Fail");
        using var provider = (IDisposable)app.ServiceProvider;
        var failure = await Assert.ThrowsAsync<ModulePhaseException>(() => app.InitializeModulesAsync(app.ServiceProvider));
        Assert.Equal("Initialize", failure.PhaseName);
        Assert.Equal(typeof(FailModule), failure.ModuleType);
        Assert.IsType<FormatException>(failure.InnerException);
    }

    [Fact]
    public void ConfigurationContextDisposesOnlyItsOwnProvider()
    {
        var services = new ServiceCollection();
        services.AddSingleton<DisposableService>();
        var context = new BonConfigurationContext(services);
        var temporary = context.GetRequiredService<DisposableService>();
        context.Dispose();
        Assert.True(temporary.Disposed);

        using var provider = services.BuildServiceProvider();
        using (var initialized = new BonInitializedContext(provider))
        {
            Assert.False(initialized.GetRequiredService<DisposableService>().Disposed);
        }
        Assert.False(provider.GetRequiredService<DisposableService>().Disposed);
    }

    [Fact]
    public void BootstrapConstructorAcceptsPreRegisteredInstance()
    {
        var marker = new Marker();
        var services = new ServiceCollection();
        services.AddSingleton(marker);
        var app = new BonModularityApplication<ConstructorRoot>(services, "ctor", "Constructor");
        using var provider = (IDisposable)app.ServiceProvider;
        Assert.Same(marker, app.ServiceProvider.GetRequiredService<ConstructorRoot>().Marker);
        Assert.False(BonModule.IsBonyanModule(typeof(GenericRoot<>)));
    }

    public sealed class DisposableService : IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    public sealed class ConstructorRoot(Marker marker) : BonModule
    {
        public Marker Marker { get; } = marker;
    }

    public sealed class GenericRoot<T> : BonModule { }

    public sealed class Marker { }
    public sealed class Dependency : BonModule { }

    [DependsOn(typeof(Dependency))]
    public sealed class Root : BonModule
    {
        public bool Initialized { get; private set; }
        public Root() => DependOn<Dependency>();
        public override ValueTask OnInitializeAsync(BonInitializedContext context, CancellationToken cancellationToken = default)
        {
            Initialized = true;
            return ValueTask.CompletedTask;
        }
    }

    public sealed class Plugin : BonModule
    {
        public Plugin() => DependOn<Root>();
    }

    [DependsOn(typeof(CycleB))]
    public sealed class CycleA : BonModule { }
    [DependsOn(typeof(CycleA))]
    public sealed class CycleB : BonModule { }

    public sealed class CancelModule : BonModule
    {
        public override ValueTask OnInitializeAsync(BonInitializedContext context, CancellationToken cancellationToken = default)
            => throw new OperationCanceledException();
    }

    public sealed class FailModule : BonModule
    {
        public override ValueTask OnInitializeAsync(BonInitializedContext context, CancellationToken cancellationToken = default)
            => throw new FormatException("Test failure");
    }
}