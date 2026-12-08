using Bonyan.Domain;
using Bonyan.Messaging.Abstractions;
using Bonyan.Messaging.OutBox;
using Bonyan.Messaging.OutBox.HostedServices;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Newtonsoft.Json;
using Xunit;

namespace Bonyan.Messaging.Outbox.Tests;

public sealed class OutboxLeaseContractTests
{
    [Fact]
    public async Task LeaseLossDuringPublicationCancelsProducerWithoutAcknowledgement()
    {
        var actual = new InMemoryOutboxStore();
        var message = BonOutboxMessage.Create("*", JsonConvert.SerializeObject(new TestMessageEvent()),
            typeof(TestMessageEvent).AssemblyQualifiedName!, "{}", null);
        await actual.AddAsync(message);
        var lease = (await actual.ClaimAsync(DateTime.UtcNow, TimeSpan.FromMinutes(1), 3))!;
        var store = new Mock<IOutboxDeliveryStore>();
        store.Setup(s => s.ClaimAsync(It.IsAny<DateTime>(), It.IsAny<TimeSpan>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(lease);
        store.SetupSequence(s => s.RenewAsync(message.Id, lease.LeaseId!.Value, It.IsAny<DateTime>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true).ReturnsAsync(false);
        var producer = new BlockingProducer();
        using var worker = new OutboxProcessorHostedService(store.Object, producer, NullLogger<OutboxProcessorHostedService>.Instance,
            Options.Create(new BonOutboxDeliveryOptions { BatchSize = 1, LeaseDuration = TimeSpan.FromSeconds(3) }));
        await worker.ProcessPendingAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(producer.Cancelled);
        store.Verify(s => s.AcknowledgeAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
        store.Verify(s => s.FailAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task InMemoryStoreFencesExpiredAndReclaimedLeases()
    {
        var store = new InMemoryOutboxStore();
        var message = BonOutboxMessage.Create("*", "payload", "type", "{}", null);
        await store.AddAsync(message);
        var now = DateTime.UtcNow;
        var leaseDuration = TimeSpan.FromSeconds(5);
        var first = (await store.ClaimAsync(now, leaseDuration, 2))!;
        Assert.Null(await store.ClaimAsync(now, leaseDuration, 2));
        var second = (await store.ClaimAsync(now.AddSeconds(6), leaseDuration, 2))!;
        Assert.False(await store.AcknowledgeAsync(message.Id, first.LeaseId!.Value, now.AddSeconds(6)));
        Assert.True(await store.FailAsync(message.Id, second.LeaseId!.Value, now.AddSeconds(6), null, "failed"));
        Assert.Single(await store.GetDeadLettersAsync());
        Assert.True(await store.RequeueAsync(message.Id));
        Assert.Equal(0, Assert.Single(await store.GetPendingMessagesAsync()).Attempts);
    }

    private sealed class BlockingProducer : IBonMessageProducer
    {
        public bool Cancelled { get; private set; }

        public async Task PublishAsync<TMessage>(string serviceName, TMessage message, IDictionary<string, object>? headers = null,
            string? correlationId = null, string? replyQueue = null, CancellationToken cancellationToken = default)
            where TMessage : class
        {
            try { await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken); }
            catch (OperationCanceledException) { Cancelled = true; throw; }
        }
    }
}
