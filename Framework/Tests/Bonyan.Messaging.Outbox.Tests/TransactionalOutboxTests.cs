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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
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
        using var worker = new OutboxProcessorHostedService(db.Store, producer, NullLogger<OutboxProcessorHostedService>.Instance);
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

    public sealed class SqlServerTheoryAttribute : TheoryAttribute
    {
        public SqlServerTheoryAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("BONYAN_TEST_SQLSERVER")))
                Skip = "Set BONYAN_TEST_SQLSERVER to an authorized SQL Server test instance.";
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
        : BonDbContext<BusinessContext>(options), IBonOutBoxDbContext
    {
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

        private static BonModularityApplication<DatabaseModule> CreateApplication(DbContextOptions<BusinessContext> options) =>
            new(new ServiceCollection(), "outbox-test", "Outbox", configuration =>
            {
                configuration.Services.AddTransient(sp => new BusinessContext(options) { ServiceProvider = new BonLazyServiceProvider(sp) });
                configuration.Services.AddEntityFrameworkOutboxStore<BusinessContext>();
            });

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
