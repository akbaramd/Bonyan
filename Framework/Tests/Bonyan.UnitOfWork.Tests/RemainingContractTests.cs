using Bonyan.DependencyInjection.Events;
using Bonyan.DynamicProxy;
using Bonyan.Modularity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bonyan.UnitOfWork.Tests;

public sealed class RemainingContractTests
{
    [Fact]
    public async Task DisabledManagerDelegatesReservationAndCurrent()
    {
        await using var environment = new TestEnvironment();
        var manager = new AlwaysDisableTransactionsBonUnitOfWorkManager((BonUnitOfWorkManager)environment.Manager);
        Assert.Null(manager.Current);
        await using var reserved = manager.Reserve("request");
        manager.BeginReserved("request", new(true));
        Assert.Same(reserved, manager.Current);
        Assert.False(reserved.Options.IsTransactional);
        await reserved.CompleteAsync();
    }

    [Fact]
    public void RegistrationHonorsIgnoreTypesAndConventions()
    {
        var registered = new OnServiceRegisteredContext(typeof(PolicyCoverageTests.ConventionService), typeof(PolicyCoverageTests.ConventionService));
        UnitOfWorkInterceptorRegistrar.RegisterIfNeeded(registered);
        UnitOfWorkInterceptorRegistrar.RegisterIfNeeded(registered);
        Assert.Equal(typeof(BonUnitOfWorkInterceptor), Assert.Single(registered.Interceptors));
        DynamicProxyIgnoreTypes.Add<Ignored>();
        var ignored = new OnServiceRegisteredContext(typeof(Ignored), typeof(Ignored));
        UnitOfWorkInterceptorRegistrar.RegisterIfNeeded(ignored);
        Assert.Empty(ignored.Interceptors);
        var plain = new OnServiceRegisteredContext(typeof(object), typeof(object));
        UnitOfWorkInterceptorRegistrar.RegisterIfNeeded(plain);
        Assert.Empty(plain.Interceptors);
    }

    [Fact]
    public async Task LocalPublisherDispatchesAndLegacyNullPublisherIsExplicit()
    {
        var record = new UnitOfWorkEventRecord(typeof(string), "event", 1, false);
        var dispatcher = new LocalDispatcher();
        Assert.False(((IBonUnitOfWorkEventDispatcher)dispatcher).SupportsTransactionalOutbox);
        var publisher = new BonUnitOfWorkEventPublisher([dispatcher]);
        await publisher.PublishLocalEventsAsync([record]);
        Assert.Equal(1, dispatcher.Calls);
        var empty = new NullUnitOfWorkEventPublisher();
        await empty.PublishLocalEventsAsync([]);
        await empty.PublishDistributedEventsAsync([]);
    }

    [Fact]
    public async Task ScopeDisposalFailureIsRetained()
    {
        await using var services = new ServiceCollection()
            .AddSingleton<IBonAmbientBonUnitOfWork, BonAmbientBonUnitOfWork>()
            .AddSingleton<IBonUnitOfWorkManager, BonUnitOfWorkManager>()
            .AddSingleton<IOptions<BonUnitOfWorkDefaultOptions>>(Options.Create(new BonUnitOfWorkDefaultOptions()))
            .AddSingleton<IUnitOfWorkEventPublisher, NullUnitOfWorkEventPublisher>()
            .AddTransient<IBonUnitOfWork, BonUnitOfWork>()
            .AddScoped<BrokenResource>().BuildServiceProvider();
        var owner = services.GetRequiredService<IBonUnitOfWorkManager>().Begin();
        _ = owner.ServiceProvider.GetRequiredService<BrokenResource>();
        await owner.CompleteAsync();
        await owner.DisposeAsync();
        Assert.IsType<IOException>(Assert.Single(owner.CleanupErrors));
    }

    [Fact]
    public async Task OutOfOrderOwnerDisposalKeepsNewerOwnerCurrent()
    {
        await using var environment = new TestEnvironment();
        var outer = environment.Manager.Begin();
        await using var inner = environment.Manager.Begin(requiresNew: true);
        await outer.DisposeAsync();
        Assert.Same(inner, environment.Manager.Current);
        await inner.CompleteAsync();
    }

    [Fact]
    public async Task FactoryCannotCreateAnotherDatabaseDuringCreationOrSave()
    {
        await using var environment = new TestEnvironment();
        await using var owner = environment.Manager.Begin();
        var api = owner.GetOrAddDatabaseApi("first", () =>
        {
            Assert.Throws<InvalidOperationException>(() => owner.GetOrAddDatabaseApi("recursive", () => new DatabaseApi([])));
            Assert.Throws<InvalidOperationException>(() => owner.AddDatabaseApi("recursive", new DatabaseApi([])));
            return new DatabaseApi([]);
        });
        owner.AddDatabaseApi("save", new DatabaseApi([])
        {
            SaveAction = async _ =>
            {
                Assert.Same(api, await owner.GetOrAddDatabaseApiAsync("first", _ => throw new Exception()));
                await Assert.ThrowsAsync<InvalidOperationException>(() => owner.GetOrAddDatabaseApiAsync("during-save", _ => Task.FromResult<IBonDatabaseApi>(new DatabaseApi([]))));
            }
        });
        await owner.CompleteAsync();
    }

    private sealed class Ignored : IBonUnitOfWorkEnabled;
    private sealed class BrokenResource : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.FromException(new IOException("scope disposal"));
    }
    private sealed class LocalDispatcher : IBonUnitOfWorkEventDispatcher
    {
        public int Calls { get; private set; }
        public bool CanDispatch(UnitOfWorkEventRecord record, BonUnitOfWorkEventChannel channel) => channel == BonUnitOfWorkEventChannel.Local;
        public Task DispatchAsync(UnitOfWorkEventRecord record, BonUnitOfWorkEventChannel channel, CancellationToken cancellationToken = default)
        { Calls++; return Task.CompletedTask; }
    }
}
