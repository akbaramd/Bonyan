using Bonyan.Domain.Enumerations;
using Bonyan.DependencyInjection.ServiceProvider;
using Bonyan.Domain.Aggregate;
using Bonyan.Domain.DomainEvent.Abstractions;
using Bonyan.Domain.Entities;
using Bonyan.Domain.Repository.Abstractions;
using Bonyan.Domain.Specification.Abstractions;
using Bonyan.Domain.Specifications;
using Bonyan.EntityFrameworkCore.Repositories;
using Bonyan.EntityFrameworkCore.Specifications;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.EntityFrameworkCore.Tests;

public sealed class DomainPersistenceInvariantTests
{
    [Fact]
    public async Task PredicateCompositionAndMultipleOrderingTranslateToSql()
    {
        await using var database = await Database.CreateAsync();
        var greater = new BonPredicateSpecification<Entry>(x => x.Rank > 0);
        var lower = new BonPredicateSpecification<Entry>(x => x.Id < 4);
        var context = new EfCoreSpecificationContext<Entry>(database.Context.Entries);
        greater.And(lower).Not().Not().Handle(context);
        context.ApplyOrderBy(x => x.Rank);
        context.ApplyThenByDescending(x => x.Id);
        Assert.Equal(new[] { 2, 1, 3 }, await context.Query.Select(x => x.Id).ToArrayAsync());
        Assert.Contains("ORDER BY", context.Query.ToQueryString());
        var unordered = new EfCoreSpecificationContext<Entry>(database.Context.Entries);
        Assert.Throws<InvalidOperationException>(() => unordered.ApplyThenBy(x => x.Id));
    }

    [Fact]
    public async Task RepositoryHonorsFindGetCancellationAndSortContracts()
    {
        await using var database = await Database.CreateAsync();
        var repository = database.Repository;
        Assert.Null(await repository.FindByIdAsync(100));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => repository.GetByIdAsync(100));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => repository.GetOneAsync(x => x.Id == 100));

        BonPaginatedSpecification<Entry> spec = new Sorted(0, 2, "Id", "desc");
        var page = await repository.PaginatedAsync(spec);
        Assert.Equal(new[] { 3, 2 }, page.Results.Select(x => x.Id));
        Assert.Equal(3, page.TotalCount);
        var predicate = new BonPredicateSpecification<Entry>(x => x.Rank == 1);
        Assert.Equal(2, await repository.CountAsync(predicate));
        Assert.True(await repository.ExistsAsync(predicate));
        Assert.Empty((await repository.PaginatedAsync(x => true, 0, 0)).Results);
        await Assert.ThrowsAsync<ArgumentException>(() => repository.PaginatedAsync(new Sorted(0, 2, "Missing", "asc")));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repository.PaginatedAsync(x => true, -1, 0));

        using var source = new CancellationTokenSource();
        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.FindByIdAsync(1, source.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.AddAsync(new Entry { Id = 4 }, true, source.Token));
        Assert.Equal(3, await database.Context.Entries.CountAsync());
    }

    [Fact]
    public async Task BatchInsertEnumeratesExactlyOnceAndValidatesBeforeTracking()
    {
        await using var database = await Database.CreateAsync();
        var calls = 0;
        IEnumerable<Entry> Once()
        {
            if (++calls != 1) throw new InvalidOperationException("Enumerated twice.");
            yield return new Entry { Id = 4, Rank = 4 };
        }

        await database.Repository.AddRangeAsync(Once(), autoSave: true);
        Assert.Equal(1, calls);
        Assert.NotNull(await database.Repository.FindByIdAsync(4));
        await Assert.ThrowsAsync<ArgumentException>(() => database.Repository.AddRangeAsync([new Entry { Id = 5 }, null!]));
        Assert.Empty(database.Context.ChangeTracker.Entries<Entry>().Where(x => x.State == EntityState.Added));
    }

    [Fact]
    public async Task SoftDeleteRestoreAndAuditSurviveRoundTripThroughAllSaveOverloads()
    {
        await using var database = await Database.CreateAsync();
        var context = database.Context;
        var entity = await context.Entries.SingleAsync(x => x.Id == 1);
        var createdAt = entity.CreatedAt;
        var deletedAt = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        entity.SoftDelete(deletedAt);
        context.SaveChanges();
        context.ChangeTracker.Clear();
        Assert.False(await context.Entries.AnyAsync(x => x.Id == 1));
        var deleted = await context.Entries.IgnoreQueryFilters().SingleAsync(x => x.Id == 1);
        Assert.Equal(deletedAt, deleted.DeletedAt);
        Assert.Equal(createdAt, deleted.CreatedAt);
        Assert.NotNull(deleted.ModifiedAt);
        deleted.Rank = 9;
        await context.SaveChangesAsync(true);
        Assert.Equal(deletedAt, deleted.DeletedAt);
        deleted.Restore();
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        var restored = await context.Entries.SingleAsync(x => x.Id == 1);
        Assert.False(restored.IsDeleted);
        Assert.Null(restored.DeletedAt);
        Assert.Equal(createdAt, restored.CreatedAt);
    }

    [Fact]
    public async Task EventsRaisedDuringDispatchRemainPendingAndFailedEventsAreRetained()
    {
        await using var database = await Database.CreateAsync();
        var context = database.Context;
        var entity = await context.Entries.SingleAsync(x => x.Id == 1);
        var first = new Changed(1);
        var failed = new Changed(2);
        var later = new Changed(3);
        entity.Raise(first);
        entity.Raise(failed);
        var dispatcher = new RecordingDispatcher(domainEvent =>
        {
            if (ReferenceEquals(domainEvent, first)) entity.Raise(later);
            if (ReferenceEquals(domainEvent, failed)) throw new InvalidOperationException("Handler failed");
        });
        using var provider = new ServiceCollection()
            .AddSingleton<IBonDomainEventDispatcher>(dispatcher).BuildServiceProvider();
        context.ServiceProvider = new BonLazyServiceProvider(provider);
        await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync(true));
        Assert.Equal(new IBonDomainEvent[] { failed, later }, entity.DomainEvents);
        Assert.Equal(new IBonDomainEvent[] { first, failed }, dispatcher.Attempted);
    }

    [Fact]
    public async Task EnumerationMappingRejectsUnknownDatabaseValues()
    {
        await using var database = await Database.CreateAsync();
        var context = database.Context;
        Assert.Same(EntryStatus.Active, (await context.Entries.SingleAsync(x => x.Id == 1)).Status);
        context.ChangeTracker.Clear();
        await context.Database.ExecuteSqlRawAsync("UPDATE Entries SET StatusId = 99 WHERE Id = 1");
        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Entries.SingleAsync(x => x.Id == 1));
    }

    [Fact]
    public async Task DatabaseFailureDoesNotAcknowledgePendingDomainEvents()
    {
        await using var database = await Database.CreateAsync();
        var context = database.Context;
        var entity = new Entry { Id = 1, Rank = 100 };
        var pending = new Changed(99);
        entity.Raise(pending);
        var dispatcher = new RecordingDispatcher(_ => { });
        using var provider = new ServiceCollection()
            .AddSingleton<IBonDomainEventDispatcher>(dispatcher).BuildServiceProvider();
        context.ServiceProvider = new BonLazyServiceProvider(provider);
        context.Entries.Add(entity);
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        Assert.Same(pending, Assert.Single(entity.DomainEvents));
        Assert.Empty(dispatcher.Attempted);
    }

    public sealed class EntryStatus(int id, string name) : BonEnumeration(id, name)
    {
        public static readonly EntryStatus Active = new(1, "active");
    }

    public sealed class Entry : BonFullAggregateRoot<int>
    {
        public int Rank { get; set; }
        public EntryStatus Status { get; set; } = EntryStatus.Active;
        public void Raise(IBonDomainEvent domainEvent) => AddDomainEvent(domainEvent);
    }

    public sealed class Context(DbContextOptions<Context> options) : BonDbContext<Context>(options)
    {
        public DbSet<Entry> Entries => Set<Entry>();
    }

    private sealed class Sorted(int skip, int take, string property, string? direction)
        : BonPaginatedAndSortableSpecification<Entry>(skip, take, property, direction)
    {
        public override void Handle(IBonSpecificationContext<Entry> context) { }
    }

    private sealed record Changed(int Value) : IBonDomainEvent;

    private sealed class RecordingDispatcher(Action<IBonDomainEvent> onDispatch) : IBonDomainEventDispatcher
    {
        public List<IBonDomainEvent> Attempted { get; } = [];

        public Task DispatchAsync<TEvent>(TEvent domainEvent, CancellationToken cancellationToken = default)
            where TEvent : IBonDomainEvent
        {
            Attempted.Add(domainEvent);
            onDispatch(domainEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class ContextProvider(Context context) : IBonDbContextProvider<Context>
    {
        public Task<Context> GetDbContextAsync() => Task.FromResult(context);
    }

    private sealed class Database(SqliteConnection connection, Context context, ServiceProvider provider) : IAsyncDisposable
    {
        public Context Context { get; } = context;
        public IBonRepository<Entry, int> Repository { get; } =
            new EfCoreBonRepository<Entry, int, Context> { LazyServiceProvider = new BonLazyServiceProvider(provider) };

        public static async Task<Database> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<Context>().UseSqlite(connection).Options;
            var context = new Context(options);
            await context.Database.EnsureCreatedAsync();
            context.Entries.AddRange(new Entry { Id = 1, Rank = 1 },
                new Entry { Id = 2, Rank = 1 }, new Entry { Id = 3, Rank = 2 });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            var provider = new ServiceCollection().AddSingleton<IBonDbContextProvider<Context>>(new ContextProvider(context))
                .BuildServiceProvider();
            return new Database(connection, context, provider);
        }

        public async ValueTask DisposeAsync()
        {
            await provider.DisposeAsync();
            await Context.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
