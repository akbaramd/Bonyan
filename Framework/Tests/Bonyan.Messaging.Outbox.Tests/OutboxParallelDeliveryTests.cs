using System.Collections.Concurrent;
using Bonyan.Domain;
using Bonyan.Messaging.Abstractions;
using Bonyan.Messaging.OutBox;
using Bonyan.Messaging.OutBox.HostedServices;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using Xunit;

namespace Bonyan.Messaging.Outbox.Tests;

public sealed class OutboxParallelDeliveryTests
{
    [Fact]
    public async Task ParallelWorkerHonorsBatchAndConcurrencyLimitsWithoutDuplicateClaims()
    {
        var store = new InMemoryOutboxStore();
        var producer = new ControlledProducer(4);
        for (var index = 0; index < 17; index++)
            await store.AddAsync(BonOutboxMessage.Create("test", JsonConvert.SerializeObject(new TestMessageEvent()),
                typeof(TestMessageEvent).AssemblyQualifiedName!, "{}", null));
        using var worker = new OutboxProcessorHostedService(store, producer, NullLogger<OutboxProcessorHostedService>.Instance,
            Options.Create(new BonOutboxDeliveryOptions { BatchSize = 10, MaxConcurrentDeliveries = 4 }));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var batch = worker.ProcessPendingAsync(timeout.Token);
        try
        {
            await producer.ReachedLimit.Task.WaitAsync(timeout.Token);
            Assert.Equal(4, producer.Active);
            Assert.Equal(4, producer.Seen.Count);
        }
        finally { producer.Release.TrySetResult(); }
        await batch.WaitAsync(timeout.Token);
        Assert.Equal(10, producer.Seen.Count);
        Assert.Equal(7, (await store.GetPendingMessagesAsync()).Count());
        await worker.ProcessPendingAsync(timeout.Token);
        Assert.Empty(await store.GetPendingMessagesAsync());
        Assert.Equal(17, producer.Seen.Count);
        Assert.All(producer.Seen.Values, calls => Assert.Equal(1, calls));
        Assert.Equal(0, producer.Active);
        Assert.Empty(await store.GetDeadLettersAsync());
    }

    [Fact]
    public async Task HostedWorkerDrainsBacklogWithoutWaitingForPollInterval()
    {
        var store = new InMemoryOutboxStore();
        var producer = new ControlledProducer(1);
        for (var index = 0; index < 3; index++)
            await store.AddAsync(BonOutboxMessage.Create("test", JsonConvert.SerializeObject(new TestMessageEvent()),
                typeof(TestMessageEvent).AssemblyQualifiedName!, "{}", null));
        producer.Release.TrySetResult();
        using var worker = new OutboxProcessorHostedService(store, producer, NullLogger<OutboxProcessorHostedService>.Instance,
            Options.Create(new BonOutboxDeliveryOptions { BatchSize = 1, PollInterval = TimeSpan.FromMinutes(10) }));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await worker.StartAsync(timeout.Token);
            while ((await store.GetPendingMessagesAsync()).Any())
                await Task.Delay(10, timeout.Token);
            Assert.Equal(3, producer.Seen.Count);
        }
        finally { await worker.StopAsync(CancellationToken.None); }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(33)]
    public void InvalidConcurrencyRejected(int concurrency)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new OutboxProcessorHostedService(new InMemoryOutboxStore(),
            new ControlledProducer(1), NullLogger<OutboxProcessorHostedService>.Instance,
            Options.Create(new BonOutboxDeliveryOptions { MaxConcurrentDeliveries = concurrency })));
    }

    private sealed class ControlledProducer(int limit) : IBonMessageProducer
    {
        private int active;
        public int Active => Volatile.Read(ref active);
        public ConcurrentDictionary<string, int> Seen { get; } = new();
        public TaskCompletionSource ReachedLimit { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task PublishAsync<TMessage>(string serviceName, TMessage message,
            IDictionary<string, object>? headers = null, string? correlationId = null, string? replyQueue = null,
            CancellationToken cancellationToken = default) where TMessage : class
        {
            Seen.AddOrUpdate((string)headers!["Bonyan.OutboxMessageId"], 1, (_, calls) => calls + 1);
            var count = Interlocked.Increment(ref active);
            try
            {
                if (count == limit) ReachedLimit.TrySetResult();
                Assert.InRange(count, 1, limit);
                await Release.Task.WaitAsync(cancellationToken);
            }
            finally { Interlocked.Decrement(ref active); }
        }
    }
}
