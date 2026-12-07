using System.Diagnostics;
using Bonyan;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Bonyan.AspNetCore;
using Bonyan.DependencyInjection.Common;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.AspNetCore.Tests;

public class WebBootstrapTests
{
    [Fact]
    public async Task WebHostUsesItsOwnProviderForModuleLifecycle()
    {
        var calls = 0;
        var builder = BonyanWebApplication.CreateModularBuilder<Root>("test-web", "Test Web", context => calls++);
        await using var app = await builder.BuildAsync();
        var modular = app.Services.GetRequiredService<IBonModularityApplication>();
        Assert.Equal(1, calls);
        Assert.Same(app.Services, modular.ServiceProvider);
        Assert.Same(app.Services, app.Services.GetRequiredService<IBonObjectAccessor<IServiceProvider>>().Value);
        var root = app.Services.GetRequiredService<Root>();
        Assert.Same(root, modular.Modules.Single(m => m.ModuleType == typeof(Root)).Instance);
        Assert.Equal(new[] { "initialize", "pre-web", "web", "post-web" }, root.Phases);
    }

    [Fact]
    public async Task WebPhaseFailurePreservesModuleAndPhase()
    {
        var builder = BonyanWebApplication.CreateModularBuilder<FailingRoot>("test-fail", "Test Fail");
        var exception = await Assert.ThrowsAsync<ModulePhaseException>(() => builder.BuildAsync());
        Assert.Equal("Application", exception.PhaseName);
        Assert.Equal(typeof(FailingRoot), exception.ModuleType);
        Assert.IsType<FormatException>(exception.InnerException);
    }

    [Fact]
    public async Task BuildHonorsCancellation()
    {
        var builder = BonyanWebApplication.CreateModularBuilder<Root>("test-cancel", "Test Cancel");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            builder.BuildAsync(cancellationToken: new CancellationToken(canceled: true)));
    }

    [Fact]
    public async Task WebHostStartsAndServesHttpWithoutFallbackContainer()
    {
        var builder = BonyanWebApplication.CreateModularBuilder<Root>("http", "HTTP", "--environment=Production");
        await using var app = await builder.BuildAsync();
        Assert.Same(app.Services.GetRequiredService<DiagnosticListener>(),
            app.Services.GetRequiredService<DiagnosticSource>());
        app.Urls.Clear();
        app.Urls.Add("http://127.0.0.1:0");
        app.MapGet("/core-boundary-test", () => "ok");
        await app.StartAsync();
        try
        {
            var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!;
            using var client = new HttpClient();
            Assert.Equal("ok", await client.GetStringAsync(addresses.Addresses.Single() + "/core-boundary-test"));
        }
        finally
        {
            await app.StopAsync();
            Assert.Equal("shutdown", app.Services.GetRequiredService<Root>().Phases.Last());
        }
    }

    [Fact]
    public async Task AutofacFactoriesRespectScopeAndKey()
    {
        var builder = BonyanWebApplication.CreateModularBuilder<Root>("di", "DI");
        builder.Services.AddScoped<Marker>();
        builder.Services.AddScoped<FactoryProduct>(sp => new FactoryProduct(sp.GetRequiredService<Marker>()));
        builder.Services.AddKeyedScoped<FactoryProduct>("key",
            (sp, key) => new FactoryProduct(sp.GetRequiredService<Marker>(), key?.ToString()));
        await using var app = await builder.BuildAsync();
        using var a = app.Services.CreateScope();
        using var b = app.Services.CreateScope();
        var aMarker = a.ServiceProvider.GetRequiredService<Marker>();
        var aProduct = a.ServiceProvider.GetRequiredService<FactoryProduct>();
        Assert.Same(aMarker, aProduct.Marker);
        Assert.Same(aProduct, a.ServiceProvider.GetRequiredService<FactoryProduct>());
        var keyed = a.ServiceProvider.GetRequiredKeyedService<FactoryProduct>("key");
        Assert.Same(aMarker, keyed.Marker);
        Assert.Equal("key", keyed.Key);
        Assert.NotSame(aMarker, b.ServiceProvider.GetRequiredService<Marker>());
    }

    [Fact]
    public async Task WebPhaseFailureRunsCoreShutdownBeforeDisposingProvider()
    {
        var trace = new ShutdownTrace();
        var builder = BonyanWebApplication.CreateModularBuilder<FailingRoot>("fail-cleanup", "Fail Cleanup",
            context => context.Services.AddSingleton(trace));
        var failure = await Assert.ThrowsAsync<ModulePhaseException>(() => builder.BuildAsync());
        Assert.Equal("Application", failure.PhaseName);
        Assert.Equal(1, trace.Count);
    }

    [Fact]
    public async Task HostedProviderDisposesOnlyOwnedModules()
    {
        var trace = new OwnershipTrace();
        var supplied = new ExternalModule(trace);
        var builder = BonyanWebApplication.CreateModularBuilder<OwnedModule>("owned-web", "Owned Web",
            context =>
            {
                context.Services.AddSingleton(trace);
                context.Services.AddSingleton(supplied);
            });
        await using (var app = await builder.BuildAsync())
        {
            Assert.Same(supplied, app.Services.GetRequiredService<ExternalModule>());
        }
        Assert.Equal(1, trace.OwnedDisposals);
        Assert.Equal(0, trace.ExternalDisposals);
        supplied.Dispose();
        Assert.Equal(1, trace.ExternalDisposals);
    }

    public sealed class OwnershipTrace
    {
        public int OwnedDisposals { get; set; }
        public int ExternalDisposals { get; set; }
    }

    [DependsOn(typeof(ExternalModule))]
    public sealed class OwnedModule(OwnershipTrace trace) : BonWebModule
    {
        protected override void Dispose(bool disposing)
        {
            if (disposing) trace.OwnedDisposals++;
            base.Dispose(disposing);
        }
    }

    public sealed class ExternalModule(OwnershipTrace trace) : BonModule
    {
        protected override void Dispose(bool disposing)
        {
            if (disposing) trace.ExternalDisposals++;
            base.Dispose(disposing);
        }
    }

    public sealed class ShutdownTrace { public int Count { get; set; } }
    public sealed class Marker { }
    public sealed record FactoryProduct(Marker Marker, string? Key = null);

    public sealed class Root : BonWebModule
    {
        public List<string> Phases { get; } = new();
        public Root() => DependOn<BonAspNetCoreModule>();
        public override ValueTask OnInitializeAsync(BonInitializedContext context, CancellationToken cancellationToken = default)
        { Phases.Add("initialize"); return ValueTask.CompletedTask; }
        public override ValueTask OnPreApplicationAsync(BonWebApplicationContext context, CancellationToken cancellationToken = default)
        { Phases.Add("pre-web"); return ValueTask.CompletedTask; }
        public override ValueTask OnApplicationAsync(BonWebApplicationContext context, CancellationToken cancellationToken = default)
        { Phases.Add("web"); return ValueTask.CompletedTask; }
        public override ValueTask OnPostApplicationAsync(BonWebApplicationContext context, CancellationToken cancellationToken = default)
        { Phases.Add("post-web"); return ValueTask.CompletedTask; }
        public override ValueTask OnShutdownAsync(BonShutdownContext context, CancellationToken cancellationToken = default)
        { Phases.Add("shutdown"); return ValueTask.CompletedTask; }
    }

    public sealed class FailingRoot : BonWebModule
    {
        public override ValueTask OnApplicationAsync(BonWebApplicationContext context, CancellationToken cancellationToken = default)
            => throw new FormatException("Web phase failure");
        public override ValueTask OnShutdownAsync(BonShutdownContext context, CancellationToken cancellationToken = default)
        {
            var trace = context.GetService<ShutdownTrace>();
            if (trace is not null) trace.Count++;
            return ValueTask.CompletedTask;
        }
    }
}
