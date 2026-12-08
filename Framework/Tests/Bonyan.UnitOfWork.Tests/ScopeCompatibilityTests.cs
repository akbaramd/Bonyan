using System.Reflection;
using Bonyan.Castle.DynamicProxy;
using Castle.DynamicProxy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Bonyan.UnitOfWork.Tests;

public sealed class ScopeCompatibilityTests
{
    [Fact]
    public async Task ManagerInitializationFailurePreservesScopeCleanupFailure()
    {
        var original = new FormatException("initialization");
        await using var services = new ServiceCollection()
            .AddSingleton<IBonAmbientBonUnitOfWork, BonAmbientBonUnitOfWork>()
            .AddSingleton<IBonUnitOfWorkManager, BonUnitOfWorkManager>()
            .AddScoped<BrokenResource>()
            .AddTransient<IBonUnitOfWork>(sp =>
            {
                _ = sp.GetRequiredService<BrokenResource>();
                throw original;
            }).BuildServiceProvider();
        var manager = services.GetRequiredService<IBonUnitOfWorkManager>();
        Assert.Same(original, Assert.Throws<FormatException>(() => manager.Begin()));
        Assert.IsType<IOException>(original.Data["Bonyan.UnitOfWork.ScopeDisposalError"]);
        Assert.Null(manager.Current);
    }

    [Fact]
    public async Task CleanupWithConfiguredLoggerDoesNotMaskFailure()
    {
        await using var services = new ServiceCollection().AddSingleton<ILogger<BonUnitOfWork>>(NullLogger<BonUnitOfWork>.Instance)
            .BuildServiceProvider();
        await using var owner = new BonUnitOfWork(services, new NullUnitOfWorkEventPublisher(), Options.Create(new BonUnitOfWorkDefaultOptions()));
        owner.Initialize(new());
        owner.Disposed += (_, _) => throw new IOException("observer");
        await owner.DisposeAsync();
        Assert.IsType<IOException>(Assert.Single(owner.CleanupErrors));
    }

    [Fact]
    public async Task CustomUnitOfWorkScopeIsReleasedAndOuterRestored()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        var ambient = new BonAmbientBonUnitOfWork();
        var outer = new BonUnitOfWork(services, new NullUnitOfWorkEventPublisher(), Options.Create(new BonUnitOfWorkDefaultOptions()));
        outer.Initialize(new());
        ambient.SetUnitOfWork(outer);
        var adapter = DispatchProxy.Create<IBonUnitOfWork, ForwardingOwner>();
        var underlying = new BonUnitOfWork(services, new NullUnitOfWorkEventPublisher(), Options.Create(new BonUnitOfWorkDefaultOptions()));
        ((ForwardingOwner)(object)adapter).Owner = underlying;
        var scope = new TestScope(adapter);
        var manager = new BonUnitOfWorkManager(ambient, scope);
        var owner = manager.Begin(requiresNew: true);
        Assert.Same(adapter, owner);
        await using (var child = manager.Begin())
        {
            Assert.Equal(owner.Id, child.Id);
            await child.CompleteAsync();
        }
        await owner.CompleteAsync();
        await owner.DisposeAsync();
        Assert.Equal(1, scope.Disposals);
        Assert.Same(outer, manager.Current);
        await outer.DisposeAsync();
    }

    [Fact]
    public async Task RequiresNewConventionIgnoresOuterPolicy()
    {
        await using var environment = new TestEnvironment();
        await using var outer = environment.Manager.Begin();
        var proxy = new ProxyGenerator().CreateInterfaceProxyWithTarget<IIndependent>(
            new Independent(environment.Manager),
            new BonAsyncDeterminationInterceptor<BonUnitOfWorkInterceptor>(new(environment.Manager,
                Options.Create(new BonUnitOfWorkDefaultOptions()), new NullUnitOfWorkTransactionBehaviourProvider())));
        Assert.True(await proxy.Write());
        Assert.Same(outer, environment.Manager.Current);
        await outer.CompleteAsync();
    }

    [Fact]
    public void OpenGenericPolicyAndCompatibilityFlagRemainAccessible()
    {
        Assert.False(BonUnitOfWorkHelper.IsUnitOfWorkMethod(typeof(Generic<>).GetMethod(nameof(Generic<int>.Run))!, out _));
#pragma warning disable CS0618
        var flag = BonUnitOfWorkManager.DisableObsoleteDbContextCreationWarning;
        var previous = flag.Value;
        try { flag.Value = true; Assert.True(BonUnitOfWorkManager.DisableObsoleteDbContextCreationWarning.Value); }
        finally { flag.Value = previous; }
#pragma warning restore CS0618
    }

    public class ForwardingOwner : DispatchProxy
    {
        public IBonUnitOfWork Owner { get; set; } = null!;
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod!.Invoke(Owner, args);
    }

    private sealed class TestScope(IBonUnitOfWork owner) : IServiceScopeFactory, IServiceScope, IServiceProvider
    {
        public int Disposals { get; private set; }
        public IServiceProvider ServiceProvider => this;
        public IServiceScope CreateScope() => this;
        public object? GetService(Type type) => type == typeof(IBonUnitOfWork) ? owner : null;
        public void Dispose() => Disposals++;
    }

    private sealed class BrokenResource : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.FromException(new IOException("scope cleanup"));
    }

    private sealed class Generic<T> { public void Run() { } }
    public interface IIndependent { [BonUnitOfWork(RequiresNew = true)] Task<bool> Write(); }
    private sealed class Independent(IBonUnitOfWorkManager manager) : IIndependent
    {
        public Task<bool> Write() => Task.FromResult(manager.Current!.Options.IsTransactional);
    }
}
