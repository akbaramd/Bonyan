using Bonyan.DependencyInjection.ServiceProvider;
using Bonyan.Domain.Entities;
using Bonyan.Domain.Repository.Abstractions;
using Bonyan.Domain.ValueObjects;
using Bonyan.EntityFrameworkCore.Repositories;
using Bonyan.Modularity;
using Bonyan.Application.Services;
using Bonyan.Domain.Specification.Abstractions;
using Bonyan.Domain.DomainEvent.Abstractions;
using Bonyan.Domain.Mediator;
using Bonyan.EntityFrameworkCore.Specifications;
using Bonyan.Mediators;
using Bonyan.Modularity.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.EntityFrameworkCore.Tests;

public sealed class SpecificationIntegrationTests
{
    [Fact]
    public async Task WhereInExecutesAgainstSqliteAndSnapshotsValues()
    {
        await using var database = await Database.CreateAsync();
        var context = new EfCoreSpecificationContext<Parent>(database.Context.Parents);
        var ids = new List<int> { 2 };
        context.ApplyWhereIn(x => x.Id, ids);
        ids.Add(1);
        Assert.Equal(2, Assert.Single(await context.Query.ToListAsync()).Id);
        Assert.Contains("WHERE", context.Query.ToQueryString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task NestedIncludeUpdatesTheRootQuery()
    {
        await using var database = await Database.CreateAsync();
        var context = new EfCoreSpecificationContext<Parent>(database.Context.Parents.AsNoTracking());
        context.AddCriteria(x => x.Id == 1);
        context.AddInclude(x => x.Children).ThenInclude(x => x.Detail);
        var parent = await context.Query.SingleAsync();
        Assert.Equal("nested", Assert.Single(parent.Children).Detail!.Name);
    }

    [Fact]
    public async Task StaleIncludeChainCannotOverwriteNewFilter()
    {
        await using var database = await Database.CreateAsync();
        var context = new EfCoreSpecificationContext<Parent>(database.Context.Parents);
        var chain = context.AddInclude(x => x.Children);
        context.AddCriteria(x => x.Id == 2);
        Assert.Throws<InvalidOperationException>(() => chain.ThenInclude(x => x.Detail));
        Assert.Equal(2, (await context.Query.SingleAsync()).Id);
    }

    [Fact]
    public async Task ReadOnlyRegistrationAndPaginationUseTheActualProvider()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<RepositoryDbContext>().UseSqlite(connection).Options;
        await using var db = new RepositoryDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var firstId = ItemId.NewId();
        var secondId = ItemId.NewId();
        db.Items.AddRange(new Item { Id = firstId, Rank = 1 }, new Item { Id = secondId, Rank = 2 });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var services = new ServiceCollection();
        services.AddSingleton<IBonDbContextProvider<RepositoryDbContext>>(new RepositoryDbContextProvider(db));
        services.AddDefaultRepository(typeof(Item), typeof(ItemRepository));
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var readOnly = scope.ServiceProvider.GetRequiredService<IBonReadOnlyRepository<Item, ItemId>>();
        var writable = scope.ServiceProvider.GetRequiredService<IBonRepository<Item, ItemId>>();
        var page = await readOnly.PaginatedAsync(query => query.Where(x => x.Rank > 0),
            query => query.OrderBy(x => x.Rank).Skip(1).Take(1), 1, 1);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(secondId, Assert.Single(page.Results).Id);
        Assert.Empty(db.ChangeTracker.Entries());
        var matching = await readOnly.FindOneAsync(
            BonEntityHelper.CreateEqualityExpressionForId<Item, ItemId>(firstId));
        Assert.Equal(firstId, matching!.Id);
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.NotNull(await writable.FindByIdAsync(firstId));
        Assert.Single(db.ChangeTracker.Entries<Item>());
    }

    public sealed class ItemId : BonBusinessId<ItemId>;
    public sealed class Item : BonEntity<ItemId>
    {
        public int Rank { get; set; }
    }

    public sealed class RepositoryDbContext(DbContextOptions<RepositoryDbContext> options)
        : BonDbContext<RepositoryDbContext>(options)
    {
        public DbSet<Item> Items => Set<Item>();
    }

    public sealed class RepositoryDbContextProvider(RepositoryDbContext context) : IBonDbContextProvider<RepositoryDbContext>
    {
        public Task<RepositoryDbContext> GetDbContextAsync() => Task.FromResult(context);
    }

    public sealed class ItemRepository : EfCoreBonRepository<Item, ItemId, RepositoryDbContext>
    {
        public ItemRepository(IServiceProvider provider)
        {
            LazyServiceProvider = new BonLazyServiceProvider(provider);
        }
    }

    [Fact]
    public void ApplicationAssemblyDoesNotReferenceEfCore()
    {
        Assert.DoesNotContain(typeof(BonApplicationService).Assembly.GetReferencedAssemblies(),
            reference => reference.Name!.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ||
                reference.Name.StartsWith("Bonyan.EntityFrameworkCore", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DomainMediatorAdapterDispatchesTheActualEventType()
    {
        var trace = new EventTrace();
        var services = new ServiceCollection();
        services.AddSingleton(trace);
        await using var application = new BonModularityApplication<IntegrationModule>(services, "domain-mediator-test", "Domain Mediator Test");
        using var scope = application.ServiceProvider.CreateScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IBonDomainEventDispatcher>();
        await dispatcher.DispatchAsync<IBonDomainEvent>(new Raised(17));
        Assert.Contains(17, trace.Values);
    }

    [DependsOn(typeof(BonDomainMediatorModule))]
    public sealed class IntegrationModule : BonModule;
    public sealed record Raised(int Value) : IBonDomainEvent;
    public sealed class EventTrace { public List<int> Values { get; } = []; }
    public sealed class Handler(EventTrace trace) : IBonEventHandler<Raised>
    {
        public Task HandleAsync(Raised @event, CancellationToken cancellationToken = default)
        {
            trace.Values.Add(@event.Value);
            return Task.CompletedTask;
        }
    }

    public sealed class Parent
    {
        public int Id { get; set; }
        public ICollection<Child> Children { get; set; } = [];
    }
    public sealed class Child
    {
        public int Id { get; set; }
        public Detail? Detail { get; set; }
    }
    public sealed class Detail
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
    }
    public sealed class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options)
    {
        public DbSet<Parent> Parents => Set<Parent>();
    }

    private sealed class Database(SqliteConnection connection, TestDbContext context) : IAsyncDisposable
    {
        public TestDbContext Context { get; } = context;
        public static async Task<Database> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<TestDbContext>().UseSqlite(connection).Options;
            var context = new TestDbContext(options);
            await context.Database.EnsureCreatedAsync();
            context.Parents.AddRange(
                new Parent { Id = 1, Children = [new Child { Id = 11, Detail = new Detail { Id = 111, Name = "nested" } }] },
                new Parent { Id = 2 });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            return new Database(connection, context);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
