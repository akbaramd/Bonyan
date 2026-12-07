using Bonyan.DependencyInjection;
using System.Data;
using Bonyan.DependencyInjection.ServiceProvider;
using Bonyan.Domain.Aggregate;
using Bonyan.Domain.DomainEvent.Abstractions;
using Bonyan.Domain.Entities;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Bonyan.MultiTenant;
using Bonyan.UnitOfWork;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.EntityFrameworkCore.Tests;

public sealed class UnitOfWorkPersistenceTests
{
    [Fact]
    public async Task TransactionIsReusedAndFlushIsInvisibleUntilCommit()
    {
        await using var db = await Database.CreateAsync();
        await using (var uow = db.Manager.Begin(isTransactional: true))
        {
            var contexts = await Task.WhenAll(Enumerable.Range(0, 32).Select(_ => db.Primary.GetDbContextAsync()));
            var context = contexts[0];
            Assert.All(contexts, candidate => Assert.Same(context, candidate));
            Assert.NotNull(context.Database.CurrentTransaction);
            context.Entries.Add(new Entry { Id = 1, Name = "one" });
            await uow.SaveChangesAsync();
            Assert.Equal(0, await db.CountEntriesAsync());
            await uow.CompleteAsync();
        }
        Assert.Equal(1, await db.CountEntriesAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExplicitRollbackAndAbandonedScopeUndoAlreadyFlushedRows(bool explicitRollback)
    {
        await using var db = await Database.CreateAsync();
        await using (var uow = db.Manager.Begin(isTransactional: true))
        {
            var context = await db.Primary.GetDbContextAsync();
            context.Entries.Add(new Entry { Id = 1, Name = "one" });
            await context.SaveChangesAsync();
            if (explicitRollback)
            {
                await uow.RollbackAsync(new CancellationToken(true));
                Assert.Empty(context.ChangeTracker.Entries());
                await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync());
            }
        }
        Assert.Equal(0, await db.CountEntriesAsync());
    }

    [Fact]
    public async Task DatabaseConstraintFailureRollsBackEarlierSuccessfulFlush()
    {
        await using var db = await Database.CreateAsync();
        await using (var uow = db.Manager.Begin(isTransactional: true))
        {
            var context = await db.Primary.GetDbContextAsync();
            context.Entries.Add(new Entry { Id = 1, Name = "one" });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            context.Entries.Add(new Entry { Id = 1, Name = "duplicate" });
            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
            Assert.True(uow.IsRollbackOnly);
            await Assert.ThrowsAsync<InvalidOperationException>(() => uow.CompleteAsync());
        }
        Assert.Equal(0, await db.CountEntriesAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TwoContextsOnSamePhysicalConnectionShareOneTransaction(bool commit)
    {
        await using var db = await Database.CreateAsync(sharedConnection: true);
        await using (var uow = db.Manager.Begin(isTransactional: true))
        {
            var primary = await db.Primary.GetDbContextAsync();
            var secondary = await db.Secondary.GetDbContextAsync();
            Assert.Same(primary.Database.CurrentTransaction!.GetDbTransaction(),
                secondary.Database.CurrentTransaction!.GetDbTransaction());
            Assert.Single(Assert.IsType<BonUnitOfWork>(uow).GetAllActiveTransactionApis());
            primary.Entries.Add(new Entry { Id = 1, Name = "one" });
            secondary.Audits.Add(new AuditEntry { Id = 1 });
            await uow.SaveChangesAsync();
            if (commit) await uow.CompleteAsync();
            else await uow.RollbackAsync();
        }
        Assert.Equal(commit ? 1 : 0, await db.CountEntriesAsync());
        Assert.Equal(commit ? 1 : 0, await db.CountAuditsAsync());
    }

    [Fact]
    public async Task IndependentSecondConnectionIsRejectedByDefault()
    {
        await using var db = await Database.CreateAsync();
        await using (var uow = db.Manager.Begin(isTransactional: true))
        {
            var primary = await db.Primary.GetDbContextAsync();
            primary.Entries.Add(new Entry { Id = 1, Name = "one" });
            await primary.SaveChangesAsync();
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.Secondary.GetDbContextAsync());
            Assert.True(uow.IsRollbackOnly);
            await Assert.ThrowsAsync<InvalidOperationException>(() => uow.CompleteAsync());
        }
        Assert.Equal(0, await db.CountEntriesAsync());
        Assert.Equal(0, await db.CountAuditsAsync());
    }

    [Fact]
    public async Task ExplicitMultipleTransactionOptInCommitsBothDatabases()
    {
        await using var db = await Database.CreateAsync();
        await using (var uow = db.Manager.Begin(new(true) { AllowMultipleTransactions = true }))
        {
            (await db.Primary.GetDbContextAsync()).Entries.Add(new Entry { Id = 1, Name = "one" });
            (await db.Secondary.GetDbContextAsync()).Audits.Add(new AuditEntry { Id = 1 });
            Assert.Equal(2, Assert.IsType<BonUnitOfWork>(uow).GetAllActiveTransactionApis().Count);
            await uow.CompleteAsync();
        }
        Assert.Equal(1, await db.CountEntriesAsync());
        Assert.Equal(1, await db.CountAuditsAsync());
    }

    [Fact]
    public async Task RequiresNewCommitsIndependentlyAndRestoresOuterTransaction()
    {
        await using var db = await Database.CreateAsync();
        await using (var outer = db.Manager.Begin(isTransactional: true))
        {
            var primary = await db.Primary.GetDbContextAsync();
            primary.Entries.Add(new Entry { Id = 1, Name = "outer" });
            await primary.SaveChangesAsync();
            await using (var inner = db.Manager.Begin(requiresNew: true, isTransactional: true))
            {
                (await db.Secondary.GetDbContextAsync()).Audits.Add(new AuditEntry { Id = 1 });
                await inner.CompleteAsync();
            }
            Assert.Same(outer, db.Manager.Current);
            Assert.Same(primary, await db.Primary.GetDbContextAsync());
            await outer.RollbackAsync();
        }
        Assert.Equal(0, await db.CountEntriesAsync());
        Assert.Equal(1, await db.CountAuditsAsync());
    }

    [Fact]
    public async Task InvalidIsolationCannotDowngradeToNontransactionalContext()
    {
        await using var db = await Database.CreateAsync();
        await using var uow = db.Manager.Begin(new(true, IsolationLevel.Chaos));
        var error = await Record.ExceptionAsync(() => db.Primary.GetDbContextAsync());
        Assert.NotNull(error);
        Assert.True(uow.IsRollbackOnly);
        Assert.Empty(Assert.IsType<BonUnitOfWork>(uow).GetAllActiveDatabaseApis());
    }

    [Fact]
    public async Task ChangingTenantInsideTrackedContextFailsClosed()
    {
        await using var db = await Database.CreateAsync();
        var tenant = db.Application.ServiceProvider.GetRequiredService<IBonCurrentTenant>();
        using var first = tenant.Change(Guid.NewGuid());
        await using var uow = db.Manager.Begin(isTransactional: true);
        await db.Primary.GetDbContextAsync();
        using (tenant.Change(Guid.NewGuid()))
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.Primary.GetDbContextAsync());
        Assert.True(uow.IsRollbackOnly);
    }

    [Fact]
    public async Task TenantChangeCannotWriteThroughAnAlreadyResolvedContext()
    {
        await using var db = await Database.CreateAsync();
        var tenant = db.Application.ServiceProvider.GetRequiredService<IBonCurrentTenant>();
        using var first = tenant.Change(Guid.NewGuid());
        await using var uow = db.Manager.Begin(isTransactional: true);
        var context = await db.Primary.GetDbContextAsync();
        using (tenant.Change(Guid.NewGuid()))
        {
            context.Entries.Add(new Entry { Id = 1, Name = "wrong tenant" });
            await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync());
        }
        Assert.True(uow.IsRollbackOnly);
        await uow.RollbackAsync();
        Assert.Equal(0, await db.CountEntriesAsync());
    }

    [Fact]
    public async Task RegisteredContextAliasesReuseTheConcreteContextAndTransaction()
    {
        await using var db = await Database.CreateAsync(registerAliases: true);
        await using var uow = db.Manager.Begin(isTransactional: true);
        var aliasProvider = db.Application.ServiceProvider.GetRequiredService<IBonDbContextProvider<IPrimaryContext>>();
        var alias = await aliasProvider.GetDbContextAsync();
        var concrete = await db.Primary.GetDbContextAsync();
        Assert.Same(alias, concrete);
        Assert.Single(Assert.IsType<BonUnitOfWork>(uow).GetAllActiveDatabaseApis());
        Assert.Single(Assert.IsType<BonUnitOfWork>(uow).GetAllActiveTransactionApis());
        await uow.CompleteAsync();
    }

    [Fact]
    public async Task FailedDomainEventHandlerRollsBackBusinessRows()
    {
        await using var db = await Database.CreateAsync();
        db.Dispatcher.Handler = (_, _) => throw new FormatException("handler");
        await using (var uow = db.Manager.Begin(isTransactional: true))
        {
            var context = await db.Primary.GetDbContextAsync();
            var entry = new Entry { Id = 1, Name = "one" };
            entry.Raise(new Changed(1));
            context.Entries.Add(entry);
            await Assert.ThrowsAsync<FormatException>(() => uow.CompleteAsync());
            Assert.Single(db.Dispatcher.Delivered);
        }
        Assert.Equal(0, await db.CountEntriesAsync());
    }

    [Fact]
    public async Task HandlerGeneratedWritesAndEventsAreFlushedInSameTransaction()
    {
        await using var db = await Database.CreateAsync();
        db.Dispatcher.Handler = async (domainEvent, token) =>
        {
            Assert.Equal(0, await db.CountEntriesAsync());
            if (domainEvent is Changed { Id: 1 })
            {
                var context = await db.Primary.GetDbContextAsync(token);
                var generated = new Entry { Id = 2, Name = "generated" };
                generated.Raise(new Changed(2));
                context.Entries.Add(generated);
            }
        };
        await using (var uow = db.Manager.Begin(isTransactional: true))
        {
            var context = await db.Primary.GetDbContextAsync();
            var entry = new Entry { Id = 1, Name = "first" };
            entry.Raise(new Changed(1));
            context.Entries.Add(entry);
            await uow.CompleteAsync();
        }
        Assert.Equal(2, await db.CountEntriesAsync());
        Assert.Equal(new[] { new Changed(1), new Changed(2) }, db.Dispatcher.Delivered.Cast<Changed>());
    }

    public sealed class Entry : BonAggregateRoot<int>
    {
        public string Name { get; set; } = "";
        public void Raise(IBonDomainEvent domainEvent) => AddDomainEvent(domainEvent);
    }

    public sealed class AuditEntry : BonEntity<int>;

    public interface IPrimaryContext : IEfDbContext;

    public sealed class PrimaryContext(DbContextOptions<PrimaryContext> options) : BonDbContext<PrimaryContext>(options), IPrimaryContext
    {
        public DbSet<Entry> Entries => Set<Entry>();
        public DbSet<AuditEntry> Audits => Set<AuditEntry>();
    }

    public sealed class SecondaryContext(DbContextOptions<SecondaryContext> options) : BonDbContext<SecondaryContext>(options)
    {
        public DbSet<AuditEntry> Audits => Set<AuditEntry>();
    }

    public sealed record Changed(int Id) : IBonDomainEvent;

    private sealed class RecordingDispatcher : IBonDomainEventDispatcher
    {
        public Func<IBonDomainEvent, CancellationToken, Task>? Handler { get; set; }
        public List<IBonDomainEvent> Delivered { get; } = [];
        public Task DispatchAsync<TEvent>(TEvent domainEvent, CancellationToken cancellationToken = default)
            where TEvent : IBonDomainEvent
        {
            Delivered.Add(domainEvent);
            return Handler?.Invoke(domainEvent, cancellationToken) ?? Task.CompletedTask;
        }
    }

    [DependsOn(typeof(BonEntityFrameworkModule))]
    public sealed class DatabaseModule : BonModule;

    private sealed class Database(DirectoryInfo directory, SqliteConnection? sharedConnection,
        DbContextOptions<PrimaryContext> primaryOptions, DbContextOptions<SecondaryContext> secondaryOptions,
        BonModularityApplication<DatabaseModule> application, RecordingDispatcher dispatcher) : IAsyncDisposable
    {
        public BonModularityApplication<DatabaseModule> Application { get; } = application;
        public RecordingDispatcher Dispatcher { get; } = dispatcher;
        public IBonUnitOfWorkManager Manager => Application.ServiceProvider.GetRequiredService<IBonUnitOfWorkManager>();
        public IBonDbContextProvider<PrimaryContext> Primary => Application.ServiceProvider.GetRequiredService<IBonDbContextProvider<PrimaryContext>>();
        public IBonDbContextProvider<SecondaryContext> Secondary => Application.ServiceProvider.GetRequiredService<IBonDbContextProvider<SecondaryContext>>();

        public static async Task<Database> CreateAsync(bool sharedConnection = false, bool registerAliases = false)
        {
            var directory = Directory.CreateTempSubdirectory("bonyan-uow-");
            var primaryString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory.FullName, "primary.db"), Pooling = false }.ToString();
            var secondaryString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory.FullName, "secondary.db"), Pooling = false }.ToString();
            SqliteConnection? connection = sharedConnection ? new(primaryString) : null;
            if (connection is not null) await connection.OpenAsync();
            var primary = new DbContextOptionsBuilder<PrimaryContext>();
            var secondary = new DbContextOptionsBuilder<SecondaryContext>();
            if (connection is not null) { primary.UseSqlite(connection); secondary.UseSqlite(connection); }
            else { primary.UseSqlite(primaryString); secondary.UseSqlite(secondaryString); }
            await using (var context = new PrimaryContext(primary.Options)) await context.Database.EnsureCreatedAsync();
            if (connection is null)
                await using (var context = new SecondaryContext(secondary.Options)) await context.Database.EnsureCreatedAsync();
            var dispatcher = new RecordingDispatcher();
            var app = new BonModularityApplication<DatabaseModule>(new ServiceCollection(), "uow-db", "Unit of work", configuration =>
            {
                configuration.Services.AddSingleton<IBonDomainEventDispatcher>(dispatcher);
                if (registerAliases) configuration.AddDbContext<PrimaryContext>(options => options.Configure(builder => builder.UseSqlite(primaryString)));
                configuration.Services.AddTransient(sp => new PrimaryContext(primary.Options) { ServiceProvider = new BonLazyServiceProvider(sp) });
                configuration.Services.AddTransient(sp => new SecondaryContext(secondary.Options) { ServiceProvider = new BonLazyServiceProvider(sp) });
            });
            return new(directory, connection, primary.Options, secondary.Options, app, dispatcher);
        }

        public async Task<int> CountEntriesAsync()
        {
            await using var context = new PrimaryContext(primaryOptions);
            return await context.Entries.CountAsync();
        }

        public async Task<int> CountAuditsAsync()
        {
            await using var context = new SecondaryContext(secondaryOptions);
            return await context.Audits.CountAsync();
        }

        public async ValueTask DisposeAsync()
        {
            await Application.DisposeAsync();
            if (sharedConnection is not null) await sharedConnection.DisposeAsync();
            directory.Delete(recursive: true);
        }
    }
}
