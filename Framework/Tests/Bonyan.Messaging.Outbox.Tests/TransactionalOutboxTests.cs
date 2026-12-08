using System.Collections.Concurrent;
using System.Diagnostics;
using Xunit.Abstractions;
using Bonyan.Messaging.Saga;
using Bonyan.StateMachine;
using Bonyan.Messaging.RabbitMQ;
using Bonyan.Messaging.RabbitMQ.HostedServices;
using RabbitMQ.Client;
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

public sealed class TransactionalOutboxTests(ITestOutputHelper output)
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

    [Fact]
    public async Task SQLiteSagaPersistsDeduplicatesAndRollsBack() => await VerifySagaAsync(await Database.CreateAsync());

    [SqlServerTheory]
    [InlineData(true)]
    public async Task SqlServerSagaPersistsDeduplicatesAndRollsBack(bool enabled)
    {
        Assert.True(enabled);
        await VerifySagaAsync(await Database.CreateSqlServerAsync());
    }

    [PostgreSqlTheory]
    [InlineData(true)]
    public async Task PostgreSqlSagaPersistsDeduplicatesAndRollsBack(bool enabled)
    {
        Assert.True(enabled);
        await VerifySagaAsync(await Database.CreatePostgreSqlAsync());
    }

    private static async Task VerifySagaAsync(Database db)
    {
        await using var lifetime = db;
        var id = Guid.NewGuid();
        var correlation = Guid.NewGuid().ToString();
        Assert.True(await ExecuteSagaAsync(db.Application.ServiceProvider, "counter", correlation, id, new Increment()));
        await using var second = db.CreateSecondApplication();
        Assert.False(await ExecuteSagaAsync(second.ServiceProvider, "counter", correlation, id, new Increment()));
        Assert.Equal(1, (await db.ReadSagaAsync()).Count);
        var failedId = Guid.NewGuid();
        await Assert.ThrowsAsync<IOException>(() => ExecuteSagaAsync(second.ServiceProvider, "counter", correlation, failedId, new Increment { Fail = true }));
        Assert.Equal(1, (await db.ReadSagaAsync()).Count);
        Assert.Equal((0, 1), await db.CountAsync());
        Assert.True(await ExecuteSagaAsync(second.ServiceProvider, "counter", correlation, failedId, new Increment()));
        Assert.False(await ExecuteSagaAsync(second.ServiceProvider, "counter", correlation, failedId, new Increment()));
        // New message IDs share one saga version, including concurrently processed deliveries.
        var ids = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToArray();
        await Task.WhenAll(ids.Select((messageId, index) => Task.Run(async () =>
        {
            var services = index % 2 == 0 ? db.Application.ServiceProvider : second.ServiceProvider;
            for (var attempt = 0; ; attempt++)
            {
                try { await ExecuteSagaAsync(services, "counter", correlation, messageId, new Increment()); return; }
                catch (DbUpdateException) when (attempt < 20) { await Task.Delay(20 + attempt * 10); }
            }
        })));
        Assert.Equal(8, (await db.ReadSagaAsync()).Count);
        Assert.Equal((0, 8), await db.CountAsync());
        Assert.False(await ExecuteSagaAsync(second.ServiceProvider, "counter", correlation, ids[0], new Increment()));
        Assert.True(await ExecuteSagaAsync(second.ServiceProvider, "other-counter", correlation, id, new Increment()));
        Assert.Equal(2, await db.CountSagasAsync());
    }

    [RabbitMqPostgreSqlFact]
    public async Task RabbitMqSagaTwoHostsPersistStateAndDeduplicateRedelivery()
    {
        await using var db = await Database.CreatePostgreSqlAsync();
        await using var other = db.CreateSecondApplication();
        var factory = new ConnectionFactory
        {
            Uri = new Uri(Environment.GetEnvironmentVariable("BONYAN_TEST_RABBITMQ_URI")!),
            DispatchConsumersAsync = true
        };
        using var connection = factory.CreateConnection();
        using var secondConnection = factory.CreateConnection();
        using var topology = connection.CreateModel();
        topology.ExchangeDeclare(BonMessagingConst.DefaultExchangeName, ExchangeType.Topic, durable: true);
        var key = $"integration-{Guid.NewGuid():N}";
        var queue = $"saga.{key}.{nameof(Increment)}";
        var mappings = new RabbitMQSagaTypeAccessor();
        mappings.AddSaga(typeof(CounterSaga), typeof(CounterState), key);
        using var firstSubscriber = new RabbitMqSubscriber(connection, db.Application.ServiceProvider);
        using var secondSubscriber = new RabbitMqSubscriber(secondConnection, other.ServiceProvider);
        using var firstWorker = new RabbitMqSagaBackgroundService(db.Application.ServiceProvider, mappings, firstSubscriber,
            NullLogger<RabbitMqSagaBackgroundService>.Instance);
        using var secondWorker = new RabbitMqSagaBackgroundService(other.ServiceProvider, mappings, secondSubscriber,
            NullLogger<RabbitMqSagaBackgroundService>.Instance);
        try
        {
            await firstWorker.StartAsync(default);
            await secondWorker.StartAsync(default);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while (true)
            {
                // Use passive declaration only after the workers have created the queue.
                try { using var check = connection.CreateModel(); if (check.QueueDeclarePassive(queue).ConsumerCount == 2) break; }
                catch (global::RabbitMQ.Client.Exceptions.OperationInterruptedException) { }
                await Task.Delay(100, timeout.Token);
            }
            using var producer = new RabbitMqProducer(connection);
            var correlation = Guid.NewGuid().ToString();
            var id = Guid.NewGuid().ToString();
            await producer.PublishAsync(queue, new Increment(), new Dictionary<string, object> { ["Bonyan.OutboxMessageId"] = id }, correlation);
            await producer.PublishAsync(queue, new Increment(), new Dictionary<string, object> { ["Bonyan.OutboxMessageId"] = id }, correlation);
            for (var i = 0; i < 4; i++) await producer.PublishAsync(queue, new Increment(), correlationId: correlation);
            while (await db.CountSagasAsync() != 1 || (await db.ReadSagaAsync()).Count != 5)
                await Task.Delay(100, timeout.Token);
            Assert.Equal((0, 5), await db.CountAsync());
        }
        finally
        {
            await firstWorker.StopAsync(default);
            await secondWorker.StopAsync(default);
            firstSubscriber.Dispose();
            secondSubscriber.Dispose();
            topology.QueueDelete(queue);
        }
    }

    [RabbitMqPostgreSqlFact]
    public async Task RabbitMqSagaRecoversCommittedDeliveryAfterConnectionLoss()
    {
        await using var db = await Database.CreatePostgreSqlAsync(pooling: true);
        await using var replacement = db.CreateSecondApplication();
        var factory = new ConnectionFactory
        {
            Uri = new Uri(Environment.GetEnvironmentVariable("BONYAN_TEST_RABBITMQ_URI")!),
            DispatchConsumersAsync = true,
            AutomaticRecoveryEnabled = false
        };
        using var survivor = factory.CreateConnection();
        using var failedHost = factory.CreateConnection();
        using var topology = survivor.CreateModel();
        topology.ExchangeDeclare(BonMessagingConst.DefaultExchangeName, ExchangeType.Topic, durable: true);
        var key = $"recovery-{Guid.NewGuid():N}";
        var queue = $"saga.{key}.{nameof(Increment)}";
        var correlation = Guid.NewGuid().ToString();
        var id = Guid.NewGuid();
        topology.QueueDeclare(queue, true, false, false);
        topology.QueueBind(queue, BonMessagingConst.DefaultExchangeName, RabbitMqRoutingKey.ForMessage(queue, typeof(Increment)));
        using var producer = new RabbitMqProducer(survivor);
        using var failedChannel = failedHost.CreateModel();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            await producer.PublishAsync(queue, new Increment(),
                new Dictionary<string, object> { ["Bonyan.OutboxMessageId"] = id.ToString() }, correlation);
            BasicGetResult? unacked;
            while ((unacked = failedChannel.BasicGet(queue, autoAck: false)) is null)
                await Task.Delay(20, deadline.Token);
            Assert.Equal(id.ToString(), unacked.BasicProperties.MessageId);
            var message = JsonConvert.DeserializeObject<Increment>(System.Text.Encoding.UTF8.GetString(unacked.Body.Span))!;
            Assert.True(await ExecuteSagaAsync(db.Application.ServiceProvider, key, correlation, id, message));
            // Simulate process/connection loss in the commit-to-ACK window. No ACK was sent.
            failedHost.Abort();
            using var subscriber = new RabbitMqSubscriber(survivor, replacement.ServiceProvider);
            var handled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            subscriber.Subscribe<Increment>(queue, async context =>
            {
                var executed = await replacement.ServiceProvider.GetRequiredService<IBonSagaExecutor>()
                    .ExecuteAsync<CounterSaga, CounterState, Increment>(key, context, deadline.Token);
                handled.TrySetResult(executed);
            });
            Assert.False(await handled.Task.WaitAsync(deadline.Token));
            Assert.Equal(1, (await db.ReadSagaAsync()).Count);
            Assert.Equal(1, await db.CountReceiptsAsync());
            Assert.Equal((0, 1), await db.CountAsync());
        }
        finally { topology.QueueDelete(queue); }
    }

    [RabbitMqPostgreSqlFact]
    public async Task RabbitMqOutboxRetainsMessageAcrossPublisherConnectionLoss()
    {
        await using var db = await Database.CreatePostgreSqlAsync(pooling: true);
        var factory = new ConnectionFactory
        {
            Uri = new Uri(Environment.GetEnvironmentVariable("BONYAN_TEST_RABBITMQ_URI")!),
            AutomaticRecoveryEnabled = false
        };
        using var healthy = factory.CreateConnection();
        using var failed = factory.CreateConnection();
        using var topology = healthy.CreateModel();
        topology.ExchangeDeclare(BonMessagingConst.DefaultExchangeName, ExchangeType.Topic, durable: true);
        var queue = topology.QueueDeclare("", false, true, true).QueueName;
        topology.QueueBind(queue, BonMessagingConst.DefaultExchangeName, RabbitMqRoutingKey.ForMessage(queue, typeof(TestMessageEvent)));
        var message = BonOutboxMessage.Create(queue, JsonConvert.SerializeObject(new TestMessageEvent()),
            typeof(TestMessageEvent).AssemblyQualifiedName!, "{}", null);
        await db.Store.AddAsync(message);
        using var brokenProducer = new RabbitMqProducer(failed);
        failed.Abort();
        var options = Options.Create(new BonOutboxDeliveryOptions { BatchSize = 1, InitialRetryDelay = TimeSpan.Zero });
        using (var worker = new OutboxProcessorHostedService(db.Store, brokenProducer,
            NullLogger<OutboxProcessorHostedService>.Instance, options))
            await worker.ProcessPendingAsync();
        var retained = Assert.Single(await db.Store.GetPendingMessagesAsync());
        Assert.Equal(message.Id, retained.Id);
        Assert.Equal(1, retained.Attempts);

        using var recoveredProducer = new RabbitMqProducer(healthy);
        using (var worker = new OutboxProcessorHostedService(db.Store, recoveredProducer,
            NullLogger<OutboxProcessorHostedService>.Instance, options))
            await worker.ProcessPendingAsync();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        BasicGetResult? delivered;
        while ((delivered = topology.BasicGet(queue, true)) is null)
            await Task.Delay(20, deadline.Token);
        Assert.Equal(message.Id.ToString("D"), delivered.BasicProperties.MessageId);
        Assert.Empty(await db.Store.GetPendingMessagesAsync());
        Assert.Empty(await ((IOutboxDeliveryStore)db.Store).GetDeadLettersAsync());
    }

    [RabbitMqPostgreSqlFact]
    [Trait("Category", "Stress")]
    public async Task RabbitMqSagaOutboxEndToEndStress()
    {
        var count = int.TryParse(Environment.GetEnvironmentVariable("BONYAN_STRESS_SAGA_MESSAGES"), out var configured)
            ? Math.Clamp(configured, 20, 2000) : 120;
        var concurrency = int.TryParse(Environment.GetEnvironmentVariable("BONYAN_STRESS_OUTBOX_CONCURRENCY"), out var lanes) ? Math.Clamp(lanes, 1, 16) : 4;
        var pooling = Environment.GetEnvironmentVariable("BONYAN_STRESS_NO_POOLING") != "1";
        await using var db = await Database.CreatePostgreSqlAsync(pooling);
        await using var other = db.CreateSecondApplication();
        var factory = new ConnectionFactory
        {
            Uri = new Uri(Environment.GetEnvironmentVariable("BONYAN_TEST_RABBITMQ_URI")!),
            DispatchConsumersAsync = true
        };
        using var connection = factory.CreateConnection();
        using var secondConnection = factory.CreateConnection();
        using var topology = connection.CreateModel();
        topology.ExchangeDeclare(BonMessagingConst.DefaultExchangeName, ExchangeType.Topic, durable: true);
        var key = $"stress-{Guid.NewGuid():N}";
        var inputQueue = $"saga.{key}.{nameof(StressInput)}";
        var sinkQueue = $"bonyan.{key}.sink";
        var mappings = new RabbitMQSagaTypeAccessor();
        mappings.AddSaga(typeof(StressSaga), typeof(CounterState), key);
        using var firstSubscriber = new RabbitMqSubscriber(connection, db.Application.ServiceProvider);
        using var secondSubscriber = new RabbitMqSubscriber(secondConnection, other.ServiceProvider);
        using var sink = new RabbitMqSubscriber(connection, db.Application.ServiceProvider);
        using var producer = new RabbitMqProducer(connection);
        using var secondProducer = new RabbitMqProducer(secondConnection);
        using var firstWorker = new RabbitMqSagaBackgroundService(db.Application.ServiceProvider, mappings, firstSubscriber, NullLogger<RabbitMqSagaBackgroundService>.Instance);
        using var secondWorker = new RabbitMqSagaBackgroundService(other.ServiceProvider, mappings, secondSubscriber, NullLogger<RabbitMqSagaBackgroundService>.Instance);
        var deliveryOptions = Options.Create(new BonOutboxDeliveryOptions { BatchSize = 16, MaxConcurrentDeliveries = concurrency, PollInterval = TimeSpan.FromMilliseconds(50) });
        using var firstOutbox = new OutboxProcessorHostedService(db.Store, producer, NullLogger<OutboxProcessorHostedService>.Instance, deliveryOptions);
        using var secondOutbox = new OutboxProcessorHostedService(other.ServiceProvider.GetRequiredService<IOutboxStore>(), secondProducer, NullLogger<OutboxProcessorHostedService>.Instance, deliveryOptions);
        var starts = new ConcurrentDictionary<string, long>();
        var deliveries = new ConcurrentDictionary<string, (Guid MessageId, double Milliseconds)>();
        var duplicates = 0;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));

        try
        {
            sink.Subscribe<StressOutput>(sinkQueue, context =>
            {
                if (starts.TryGetValue(context.CorrelationId, out var start))
                {
                    if (context.MessageId is not { } id) throw new InvalidOperationException("Missing output ID.");
                    if (!deliveries.TryAdd(context.CorrelationId, (id, Stopwatch.GetElapsedTime(start).TotalMilliseconds)))
                        Interlocked.Increment(ref duplicates);
                }
                return Task.CompletedTask;
            });
            await firstWorker.StartAsync(timeout.Token);
            await secondWorker.StartAsync(timeout.Token);
            while (true)
            {
                try { using var check = connection.CreateModel(); if (check.QueueDeclarePassive(inputQueue).ConsumerCount == 2) break; }
                catch (global::RabbitMQ.Client.Exceptions.OperationInterruptedException) { }
                await Task.Delay(50, timeout.Token);
            }
            await firstOutbox.StartAsync(timeout.Token);
            await secondOutbox.StartAsync(timeout.Token);
            var elapsed = Stopwatch.StartNew();
            for (var index = 0; index < count; index++)
            {
                var correlation = $"{key}-{index}";
                var id = Guid.NewGuid().ToString();
                starts[correlation] = Stopwatch.GetTimestamp();
                var headers = new Dictionary<string, object> { ["Bonyan.OutboxMessageId"] = id };
                await producer.PublishAsync(inputQueue, new StressInput(), headers, correlation, cancellationToken: timeout.Token);
                if (index % 4 == 0)
                    await producer.PublishAsync(inputQueue, new StressInput(), headers, correlation, cancellationToken: timeout.Token);
            }
            while (deliveries.Count != count || await db.CountAsync() != (0, 0) ||
                   await db.CountReceiptsAsync() != count)
                await Task.Delay(50, timeout.Token);
            elapsed.Stop();
            // The input queue must finish processing duplicate deliveries too.
            while (topology.QueueDeclarePassive(inputQueue).MessageCount != 0)
                await Task.Delay(50, timeout.Token);
            await firstWorker.StopAsync(timeout.Token);
            await secondWorker.StopAsync(timeout.Token);
            firstSubscriber.Dispose();
            secondSubscriber.Dispose();

            Assert.Equal(count, await db.CountSagasAsync());
            Assert.Equal(count, await db.CountReceiptsAsync());
            Assert.True(await db.AllSagaVersionsEqualAsync(1));
            Assert.Equal(count, deliveries.Values.Select(delivery => delivery.MessageId).Distinct().Count());
            Assert.Equal(0, duplicates);
            Assert.Empty(await ((IOutboxDeliveryStore)db.Store).GetDeadLettersAsync());
            var timings = deliveries.Values.Select(delivery => delivery.Milliseconds).Order().ToArray();
            output.WriteLine($"SAGA_STRESS messages={count} inputDuplicates={(count + 3) / 4} hosts=2 outboxWorkers=2 concurrency={concurrency} pooling={pooling} elapsedMs={elapsed.Elapsed.TotalMilliseconds:F2} messagesPerSec={count / elapsed.Elapsed.TotalSeconds:F2} p50Ms={Percentile(.50):F2} p95Ms={Percentile(.95):F2} p99Ms={Percentile(.99):F2} outputDuplicates={duplicates}");
            double Percentile(double percentile) => timings[(int)Math.Ceiling(count * percentile) - 1];
        }
        finally
        {
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await firstOutbox.StopAsync(shutdown.Token);
            await secondOutbox.StopAsync(shutdown.Token);
            await firstWorker.StopAsync(shutdown.Token);
            await secondWorker.StopAsync(shutdown.Token);
            firstSubscriber.Dispose();
            secondSubscriber.Dispose();
            sink.Dispose();
            topology.QueueDelete(inputQueue);
            topology.QueueDelete(sinkQueue);
        }
    }

    public sealed class StressInput : MessageEventBase;
    public sealed class StressOutput : MessageEventBase;

    public sealed class StressSaga : BonMessagingSagaMachine<CounterState>
    {
        public StressSaga()
        {
            DefineEvent<StressInput>();
            Initially(OnEvent<StressInput>()
                .Then((state, _, _) => state.Count++)
                .Publish((_, _) => new StressOutput())
                .Finalize());
        }
    }

    public sealed class RabbitMqPostgreSqlFactAttribute : FactAttribute
    {
        public RabbitMqPostgreSqlFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("BONYAN_TEST_RABBITMQ_URI")) ||
                string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("BONYAN_TEST_POSTGRESQL")))
                Skip = "Requires dedicated RabbitMQ and PostgreSQL test services.";
        }
    }

    private static Task<bool> ExecuteSagaAsync(IServiceProvider services, string key, string correlation, Guid id, Increment message)
        => services.GetRequiredService<IBonSagaExecutor>().ExecuteAsync<CounterSaga, CounterState, Increment>(
            key, new BonMessageContext<Increment>(message, correlation, null, "", services, id));

    public sealed class CounterState : IStateInstance
    {
        public string State { get; set; } = "Initial";
        public int Count { get; set; }
    }

    public sealed class Increment : MessageEventBase
    {
        public bool Fail { get; set; }
    }

    public sealed class CounterSaga : BonMessagingSagaMachine<CounterState>
    {
        public CounterSaga()
        {
            DefineEvent<Increment>();
            DuringAny(OnEvent<Increment>()
                .Then((state, _, message) => state.Count++)
                .Publish((state, _) => new TestMessageEvent())
                .ThenAsync(async (_, _, message) =>
                {
                    await Task.Yield();
                    if (message.Fail) throw new IOException("saga handler failed after enqueue");
                }));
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
        : BonDbContext<BusinessContext>(options), IBonSagaDbContext
    {
        public DbSet<BonSagaInstance> SagaInstances => Set<BonSagaInstance>();
        public DbSet<BonInboxMessage> InboxMessages => Set<BonInboxMessage>();
        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.ConfigureBonSaga();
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

        public static async Task<Database> CreatePostgreSqlAsync(bool pooling = false)
        {
            var connectionString = new NpgsqlConnectionStringBuilder(
                Environment.GetEnvironmentVariable("BONYAN_TEST_POSTGRESQL"))
            {
                Database = "bonyan_uow_test_" + Guid.NewGuid().ToString("N"),
                Pooling = pooling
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
                configuration.Services.AddEntityFrameworkSaga<BusinessContext>();
                configuration.Services.AddTransient<CounterSaga>();
                configuration.Services.AddTransient<StressSaga>();
            });

        public BonModularityApplication<DatabaseModule> CreateSecondApplication() => CreateApplication(options);

        public async Task<CounterState> ReadSagaAsync()
        {
            await using var context = new BusinessContext(options);
            return JsonConvert.DeserializeObject<CounterState>((await context.SagaInstances.SingleAsync()).StateData)!;
        }

        public async Task<int> CountReceiptsAsync()
        {
            await using var context = new BusinessContext(options);
            return await context.InboxMessages.CountAsync();
        }

        public async Task<bool> AllSagaVersionsEqualAsync(long version)
        {
            await using var context = new BusinessContext(options);
            return !await context.SagaInstances.AnyAsync(row => row.Version != version);
        }

        public async Task<int> CountSagasAsync()
        {
            await using var context = new BusinessContext(options);
            return await context.SagaInstances.CountAsync();
        }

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
                    if (context.Database.GetDbConnection() is NpgsqlConnection connection) NpgsqlConnection.ClearPool(connection);
                    await context.Database.EnsureDeletedAsync();
                }
            }
        }
    }
}
