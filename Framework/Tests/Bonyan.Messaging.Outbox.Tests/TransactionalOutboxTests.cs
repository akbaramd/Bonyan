using Bonyan.DependencyInjection.ServiceProvider;
using Bonyan.Domain;
using Bonyan.EntityFrameworkCore;
using Bonyan.Messaging.Abstractions;
using Bonyan.Messaging.OutBox;
using Bonyan.Messaging.OutBox.HostedServices;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Bonyan.UnitOfWork;
using Microsoft.Data.Sqlite;
using Microsoft.Data.SqlClient;
using Npgsql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using Xunit;

namespace Bonyan.Messaging.Outbox.Tests;

public sealed class TransactionalOutboxTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BusinessAndOutboxRowsHaveOneCommitBoundary(bool commit)
    {
        await using var db = await Database.CreateAsync();
        await using (var owner = db.Manager.Begin(isTransactional: true))
        {
            var context = await db.Provider.GetDbContextAsync();
            context.Entries.Add(new Entry());
            await db.Store.AddAsync(CreateMessage());
            await owner.SaveChangesAsync();
            Assert.Equal((0, 0), await db.CountAsync());
            if (commit) await owner.CompleteAsync();
            else await owner.RollbackAsync();
        }
        Assert.Equal(commit ? (1, 1) : (0, 0), await db.CountAsync());
    }

    [Fact]
    public async Task QueuedDistributedEventUsesRealDurableDispatcher()
    {
        await using var db = await Database.CreateAsync();
        await using (var owner = db.Manager.Begin(isTransactional: true))
        {
            (await db.Provider.GetDbContextAsync()).Entries.Add(new Entry());
            owner.EnqueueDistributedEvent(new TestMessageEvent { CorrelationId = "correlation" });
            await owner.CompleteAsync();
        }
        Assert.Equal((1, 1), await db.CountAsync());
        var message = Assert.Single(await db.Store.GetPendingMessagesAsync());
        Assert.Equal("*", message.Destination);
        Assert.Equal("correlation", message.CorrelationId);
        Assert.Equal(typeof(TestMessageEvent).AssemblyQualifiedName, message.MessageType);
    }

    [Fact]
    public async Task FailureAfterOutboxDispatchRollsBackBothRows()
    {
        await using var db = await Database.CreateAsync();
        await using (var owner = db.Manager.Begin(isTransactional: true))
        {
            (await db.Provider.GetDbContextAsync()).Entries.Add(new Entry());
            owner.EnqueueDistributedEvent(new TestMessageEvent());
            owner.AddDatabaseApi("failure", new SecondSaveFailure());
            await Assert.ThrowsAsync<IOException>(() => owner.CompleteAsync());
        }
        Assert.Equal((0, 0), await db.CountAsync());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task NonAtomicOwnersCannotStoreDurableMessages(bool transactional, bool allowMultiple)
    {
        await using var db = await Database.CreateAsync();
        await using var owner = db.Manager.Begin(new(transactional) { AllowMultipleTransactions = allowMultiple });
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.Store.AddAsync(CreateMessage()));
        Assert.True(owner.IsRollbackOnly);
        await owner.RollbackAsync();
        Assert.Equal((0, 0), await db.CountAsync());
    }

    [Fact]
    public async Task StandaloneWritesAndAcknowledgementsUseShortIndependentScopes()
    {
        await using var db = await Database.CreateAsync();
        var message = CreateMessage();
        await db.Store.AddAsync(message);
        Assert.Null(db.Manager.Current);
        Assert.Equal(message.Id, Assert.Single(await db.Store.GetPendingMessagesAsync()).Id);
        await db.Store.DeleteAsync(message.Id);
        await db.Store.DeleteAsync(message.Id);
        Assert.Empty(await db.Store.GetPendingMessagesAsync());
        Assert.Equal((0, 0), await db.CountAsync());
    }

    [Fact]
    public async Task BrokerFailureRetainsRowAndRetryUsesSameDeliveryIdentifier()
    {
        await using var db = await Database.CreateAsync();
        var message = CreateMessage();
        await db.Store.AddAsync(message);
        var producer = new RecordingProducer { Fail = true };
        using var worker = new OutboxProcessorHostedService(db.Store, producer, NullLogger<OutboxProcessorHostedService>.Instance,
            Options.Create(new BonOutboxDeliveryOptions { BatchSize = 1, InitialRetryDelay = TimeSpan.Zero }));
        await worker.ProcessPendingAsync();
        Assert.Single(await db.Store.GetPendingMessagesAsync());
        producer.Fail = false;
        await worker.ProcessPendingAsync();
        Assert.Empty(await db.Store.GetPendingMessagesAsync());
        Assert.Equal(new[] { message.Id.ToString("D"), message.Id.ToString("D") }, producer.Ids);
    }

    [Fact]
    public async Task MissingBrokerProducerCannotAcknowledgePersistedMessage()
    {
        await using var db = await Database.CreateAsync();
        await db.Store.AddAsync(CreateMessage());
        using var worker = new OutboxProcessorHostedService(db.Store,
            db.Application.ServiceProvider.GetRequiredService<IBonMessageProducer>(),
            NullLogger<OutboxProcessorHostedService>.Instance);
        await worker.ProcessPendingAsync();
        Assert.Single(await db.Store.GetPendingMessagesAsync());
    }

    [SqlServerTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SqlServerBusinessAndOutboxRowsCommitOrRollbackTogether(bool commit)
    {
        await using var db = await Database.CreateSqlServerAsync();
        await VerifyAtomicityAsync(db, commit);
    }

    [PostgreSqlTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PostgreSqlBusinessAndOutboxRowsCommitOrRollbackTogether(bool commit)
    {
        await using var db = await Database.CreatePostgreSqlAsync();
        await VerifyAtomicityAsync(db, commit);
    }

    private static async Task VerifyAtomicityAsync(Database db, bool commit)
    {
        await using (var owner = db.Manager.Begin(isTransactional: true))
        {
            (await db.Provider.GetDbContextAsync()).Entries.Add(new Entry());
            await db.Store.AddAsync(CreateMessage());
            await owner.SaveChangesAsync();
            if (commit) await owner.CompleteAsync();
            else await owner.RollbackAsync();
        }
        Assert.Equal(commit ? (1, 1) : (0, 0), await db.CountAsync());
        if (commit)
        {
            var message = Assert.Single(await db.Store.GetPendingMessagesAsync());
            await db.Store.DeleteAsync(message.Id);
            Assert.Equal((1, 0), await db.CountAsync());
        }
    }

    [Fact]
    public async Task SQLiteLeaseFencingAndRecovery() => await VerifyLeaseFencingAsync(false);

    [SqlServerTheory]
    [InlineData(true)]
    public async Task SqlServerLeaseFencingAndRecovery(bool sqlServer) => await VerifyLeaseFencingAsync(sqlServer);

    private static async Task VerifyLeaseFencingAsync(bool sqlServer)
    {
        await using var db = sqlServer ? await Database.CreateSqlServerAsync() : await Database.CreateAsync();
        await VerifyLeaseFencingAsync(db);
    }

    [PostgreSqlTheory]
    [InlineData(true)]
    public async Task PostgreSqlLeaseFencingContract(bool enabled)
    {
        Assert.True(enabled);
        await using var db = await Database.CreatePostgreSqlAsync();
        await VerifyLeaseFencingAsync(db);
    }

    private static async Task VerifyLeaseFencingAsync(Database db)
    {
        var store = Assert.IsAssignableFrom<IOutboxDeliveryStore>(db.Store);
        var message = CreateMessage();
        await store.AddAsync(message);
        var now = DateTime.UtcNow;
        var duration = TimeSpan.FromSeconds(30);
        // Two independent application containers contend for one persisted row.
        await using var otherApplication = db.CreateSecondApplication();
        var otherStore = otherApplication.ServiceProvider.GetRequiredService<IOutboxDeliveryStore>();
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(index => Task.Run(() =>
            (index % 2 == 0 ? store : otherStore).ClaimAsync(now, duration, 3))));
        var first = Assert.Single(results.OfType<BonOutboxMessage>());
        Assert.Equal(1, first.Attempts);
        Assert.NotNull(first.LeaseId);
        await store.DeleteAsync(message.Id);
        Assert.Single(await store.GetPendingMessagesAsync());
        Assert.False(await store.AcknowledgeAsync(message.Id, Guid.NewGuid(), now));
        Assert.True(await store.RenewAsync(message.Id, first.LeaseId!.Value, now.AddSeconds(15), duration));
        Assert.Null(await store.ClaimAsync(now.AddSeconds(35), duration, 3));
        var second = Assert.IsType<BonOutboxMessage>(await store.ClaimAsync(now.AddSeconds(46), duration, 3));
        Assert.Equal(2, second.Attempts);
        Assert.NotEqual(first.LeaseId, second.LeaseId);
        Assert.False(await store.AcknowledgeAsync(message.Id, first.LeaseId.Value, now.AddSeconds(46)));
        Assert.False(await store.FailAsync(message.Id, first.LeaseId.Value, now.AddSeconds(46), null, "stale"));
        Assert.True(await store.AcknowledgeAsync(message.Id, second.LeaseId!.Value, now.AddSeconds(46)));
        Assert.Empty(await store.GetPendingMessagesAsync());
    }

    [Fact]
    public async Task DeadLetterAndRequeuePreserveIdentifier()
    {
        await using var db = await Database.CreateAsync();
        var store = Assert.IsAssignableFrom<IOutboxDeliveryStore>(db.Store);
        var message = CreateMessage();
        await store.AddAsync(message);
        var now = DateTime.UtcNow;
        var duration = TimeSpan.FromSeconds(10);
        var first = (await store.ClaimAsync(now, duration, 2))!;
        Assert.True(await store.FailAsync(message.Id, first.LeaseId!.Value, now, now.AddSeconds(5), "failure"));
        Assert.Null(await store.ClaimAsync(now.AddSeconds(4), duration, 2));
        var second = (await store.ClaimAsync(now.AddSeconds(5), duration, 2))!;
        Assert.Equal(2, second.Attempts);
        Assert.Null(await store.ClaimAsync(now.AddSeconds(16), duration, 2)); // crashed final attempt
        var dead = Assert.Single(await store.GetDeadLettersAsync());
        Assert.Equal(message.Id, dead.Id);
        Assert.Empty(await store.GetPendingMessagesAsync());
        Assert.True(await store.RequeueAsync(dead.Id));
        Assert.False(await store.RequeueAsync(dead.Id));
        var retry = (await store.ClaimAsync(now.AddSeconds(17), duration, 2))!;
        Assert.Equal(message.Id, retry.Id);
        Assert.Equal(1, retry.Attempts);
    }

    [Fact]
    public async Task WorkerPersistsBackoffAndQuarantinesPoisonMessage()
    {
        await using var db = await Database.CreateAsync();
        var store = Assert.IsAssignableFrom<IOutboxDeliveryStore>(db.Store);
        var clock = new ManualClock(DateTimeOffset.UtcNow);
        var message = CreateMessage();
        await store.AddAsync(message);
        var producer = new RecordingProducer { Fail = true };
        using var worker = new OutboxProcessorHostedService(store, producer, NullLogger<OutboxProcessorHostedService>.Instance,
            Options.Create(new BonOutboxDeliveryOptions { MaxAttempts = 2, InitialRetryDelay = TimeSpan.FromSeconds(10) }), clock);
        await worker.ProcessPendingAsync();
        await worker.ProcessPendingAsync();
        Assert.Single(producer.Ids);
        var pending = Assert.Single(await store.GetPendingMessagesAsync());
        Assert.Equal(clock.GetUtcNow().UtcDateTime.AddSeconds(10), pending.NextAttemptAtUtc);
        clock.Advance(TimeSpan.FromSeconds(10));
        await worker.ProcessPendingAsync();
        Assert.Equal(2, producer.Ids.Count);
        Assert.Equal(message.Id, Assert.Single(await store.GetDeadLettersAsync()).Id);
    }

    [Fact]
    public async Task SQLiteInboxDeduplicatesAndRollsBackFailedHandler() => await VerifyInboxAsync(false);

    [SqlServerTheory]
    [InlineData(true)]
    public async Task SqlServerInboxDeduplicatesAndRollsBackFailedHandler(bool sqlServer) => await VerifyInboxAsync(sqlServer);

    private static async Task VerifyInboxAsync(bool sqlServer)
    {
        await using var db = sqlServer ? await Database.CreateSqlServerAsync() : await Database.CreateAsync();
        await VerifyInboxAsync(db);
    }

    [PostgreSqlTheory]
    [InlineData(true)]
    public async Task PostgreSqlInboxContract(bool enabled)
    {
        Assert.True(enabled);
        await using var db = await Database.CreatePostgreSqlAsync();
        await VerifyInboxAsync(db);
    }

    private static async Task VerifyInboxAsync(Database db)
    {
        var inbox = db.Application.ServiceProvider.GetRequiredService<IBonMessageInbox>();
        var id = Guid.NewGuid();
        async Task Handler(IServiceProvider services, CancellationToken token)
        {
            var context = await services.GetRequiredService<IBonDbContextProvider<BusinessContext>>().GetDbContextAsync(token);
            context.Entries.Add(new Entry());
            await services.GetRequiredService<IOutboxStore>().AddAsync(CreateMessage(), token);
        }

        await Assert.ThrowsAsync<IOException>(() => inbox.ExecuteAsync("consumer", id, async (services, token) =>
        {
            await Handler(services, token);
            await db.Manager.Current!.SaveChangesAsync(token);
            throw new IOException("handler failure");
        }));
        Assert.Equal((0, 0), await db.CountAsync());
        Assert.True(await inbox.ExecuteAsync("consumer", id, Handler));
        Assert.False(await inbox.ExecuteAsync("consumer", id, Handler));
        Assert.Equal((1, 1), await db.CountAsync());
        Assert.True(await inbox.ExecuteAsync("other-consumer", id, Handler));
        Assert.Equal((2, 2), await db.CountAsync());
    }

    [Fact]
    public async Task ConcurrentInboxClaimsRunBusinessHandlerOnce() => await VerifyConcurrentInboxAsync(false);

    [SqlServerTheory]
    [InlineData(true)]
    public async Task ConcurrentSqlServerInboxClaimsRunBusinessHandlerOnce(bool sqlServer) => await VerifyConcurrentInboxAsync(sqlServer);

    private static async Task VerifyConcurrentInboxAsync(bool sqlServer)
    {
        await using var db = sqlServer ? await Database.CreateSqlServerAsync() : await Database.CreateAsync();
        await VerifyConcurrentInboxAsync(db);
    }

    [PostgreSqlTheory]
    [InlineData(true)]
    public async Task PostgreSqlConcurrentInboxContract(bool enabled)
    {
        Assert.True(enabled);
        await using var db = await Database.CreatePostgreSqlAsync();
        await VerifyConcurrentInboxAsync(db);
    }

    private static async Task VerifyConcurrentInboxAsync(Database db)
    {
        var inbox = db.Application.ServiceProvider.GetRequiredService<IBonMessageInbox>();
        var id = Guid.NewGuid();
        var calls = 0;
        await using var secondApplication = db.CreateSecondApplication();
        var otherInbox = secondApplication.ServiceProvider.GetRequiredService<IBonMessageInbox>();
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(index => Task.Run(() =>
            (index % 2 == 0 ? inbox : otherInbox).ExecuteAsync("consumer", id, async (services, token) =>
            {
                Interlocked.Increment(ref calls);
                var context = await services.GetRequiredService<IBonDbContextProvider<BusinessContext>>().GetDbContextAsync(token);
                context.Entries.Add(new Entry());
            }))));
        Assert.Single(results.Where(result => result));
        Assert.Equal(1, calls);
        Assert.Equal((1, 0), await db.CountAsync());
    }

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan duration) => now += duration;
    }

    public sealed class SqlServerTheoryAttribute : TheoryAttribute
    {
        public SqlServerTheoryAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("BONYAN_TEST_SQLSERVER")))
                Skip = "Set BONYAN_TEST_SQLSERVER to an authorized SQL Server test instance.";
        }
    }

    public sealed class PostgreSqlTheoryAttribute : TheoryAttribute
    {
        public PostgreSqlTheoryAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("BONYAN_TEST_POSTGRESQL")))
                Skip = "Set BONYAN_TEST_POSTGRESQL to an authorized PostgreSQL test server.";
        }
    }

    private static BonOutboxMessage CreateMessage() => BonOutboxMessage.Create("test",
        JsonConvert.SerializeObject(new TestMessageEvent()), typeof(TestMessageEvent).AssemblyQualifiedName!,
        "{}", null);

    private sealed class SecondSaveFailure : IBonDatabaseApi, ISupportsSavingChanges
    {
        private int _saves;
        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            if (++_saves == 2) throw new IOException("second flush");
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingProducer : IBonMessageProducer
    {
        public bool Fail { get; set; }
        public List<string> Ids { get; } = [];
        public Task PublishAsync<TMessage>(string serviceName, TMessage message, IDictionary<string, object>? headers = null,
            string? correlationId = null, string? replyQueue = null, CancellationToken cancellationToken = default)
            where TMessage : class
        {
            Ids.Add((string)headers!["Bonyan.OutboxMessageId"]);
            Assert.IsType<TestMessageEvent>(message);
            if (Fail) throw new IOException("broker unavailable");
            return Task.CompletedTask;
        }
    }

    public sealed class Entry { public int Id { get; set; } }

    public sealed class BusinessContext(DbContextOptions<BusinessContext> options)
        : BonDbContext<BusinessContext>(options), IBonOutBoxDbContext, IBonInboxDbContext
    {
        public DbSet<BonInboxMessage> InboxMessages => Set<BonInboxMessage>();
        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.ConfigureBonOutbox().ConfigureBonInbox();
        }
        public DbSet<Entry> Entries => Set<Entry>();
        public DbSet<BonOutboxMessage> OutboxMessages { get; set; } = null!;
    }

    [DependsOn(typeof(BonEntityFrameworkModule))]
    [DependsOn(typeof(BonMessagingOutboxModule))]
    public sealed class DatabaseModule : BonModule;

    private sealed class Database(DirectoryInfo? directory, DbContextOptions<BusinessContext> options,
        BonModularityApplication<DatabaseModule> app) : IAsyncDisposable
    {
        public BonModularityApplication<DatabaseModule> Application => app;
        public IBonUnitOfWorkManager Manager => app.ServiceProvider.GetRequiredService<IBonUnitOfWorkManager>();
        public IBonDbContextProvider<BusinessContext> Provider => app.ServiceProvider.GetRequiredService<IBonDbContextProvider<BusinessContext>>();
        public IOutboxStore Store => app.ServiceProvider.GetRequiredService<IOutboxStore>();

        public static async Task<Database> CreateAsync()
        {
            var directory = Directory.CreateTempSubdirectory("bonyan-outbox-");
            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(directory.FullName, "business.db"),
                Pooling = false
            }.ToString();
            var options = new DbContextOptionsBuilder<BusinessContext>().UseSqlite(connectionString).Options;
            await using (var context = new BusinessContext(options)) await context.Database.EnsureCreatedAsync();
            return new(directory, options, CreateApplication(options));
        }

        public static async Task<Database> CreateSqlServerAsync()
        {
            var connectionString = new SqlConnectionStringBuilder(
                Environment.GetEnvironmentVariable("BONYAN_TEST_SQLSERVER"))
            {
                InitialCatalog = "Bonyan_Uow_Test_" + Guid.NewGuid().ToString("N"),
                Pooling = false
            };
            var options = new DbContextOptionsBuilder<BusinessContext>().UseSqlServer(connectionString.ConnectionString).Options;
            await using var context = new BusinessContext(options);
            // Never use the caller's catalog: only create/delete our generated test database.
            try
            {
                await context.Database.EnsureCreatedAsync();
                return new(null, options, CreateApplication(options));
            }
            catch { await context.Database.EnsureDeletedAsync(); throw; }
        }

        public static async Task<Database> CreatePostgreSqlAsync()
        {
            var connectionString = new NpgsqlConnectionStringBuilder(
                Environment.GetEnvironmentVariable("BONYAN_TEST_POSTGRESQL"))
            {
                Database = "bonyan_uow_test_" + Guid.NewGuid().ToString("N"),
                Pooling = false
            };
            var options = new DbContextOptionsBuilder<BusinessContext>().UseNpgsql(connectionString.ConnectionString).Options;
            await using var context = new BusinessContext(options);
            try
            {
                await context.Database.EnsureCreatedAsync();
                return new(null, options, CreateApplication(options));
            }
            catch { await context.Database.EnsureDeletedAsync(); throw; }
        }

        private static BonModularityApplication<DatabaseModule> CreateApplication(DbContextOptions<BusinessContext> options) =>
            new(new ServiceCollection(), "outbox-test", "Outbox", configuration =>
            {
                configuration.Services.AddTransient(sp => new BusinessContext(options) { ServiceProvider = new BonLazyServiceProvider(sp) });
                configuration.Services.AddEntityFrameworkOutboxStore<BusinessContext>();
                configuration.Services.AddEntityFrameworkInbox<BusinessContext>();
            });

        public BonModularityApplication<DatabaseModule> CreateSecondApplication() => CreateApplication(options);

        public async Task<(int Business, int Outbox)> CountAsync()
        {
            await using var context = new BusinessContext(options);
            return (await context.Entries.CountAsync(), await context.OutboxMessages.CountAsync());
        }

        public async ValueTask DisposeAsync()
        {
            try { await app.DisposeAsync(); }
            finally
            {
                if (directory is not null) directory.Delete(recursive: true);
                else
                {
                    await using var context = new BusinessContext(options);
                    await context.Database.EnsureDeletedAsync();
                }
            }
        }
    }
}
