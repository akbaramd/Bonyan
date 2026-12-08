using Bonyan.Messaging.Abstractions;
using Bonyan.Messaging.RabbitMQ;
using Bonyan.Messaging.RabbitMQ.HostedServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Bonyan.Messaging.Outbox.Tests;

public sealed class RabbitMqConsumerContractTests
{
    [Fact]
    public async Task HandlerFailurePropagatesAndEachDeliveryUsesASeparateScope()
    {
        var trace = new Trace();
        await using var services = new ServiceCollection()
            .AddSingleton(trace)
            .AddSingleton(Mock.Of<IBonMessageBus>())
            .AddScoped<Consumer>()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var mapping = new RabbitMQCosnumerTypeAccessor();
        mapping.AddMapping(typeof(Consumer), "test");
        var subscriber = new Mock<IBonMessageSubscriber>();
        var registered = new TaskCompletionSource<Func<BonMessageContext<TestMessageEvent>, Task>>(TaskCreationOptions.RunContinuationsAsynchronously);
        subscriber.Setup(s => s.Subscribe<TestMessageEvent>("test", It.IsAny<Func<BonMessageContext<TestMessageEvent>, Task>>(), false))
            .Callback<string, Func<BonMessageContext<TestMessageEvent>, Task>, bool>((_, handler, _) => registered.SetResult(handler));
        using var worker = new RabbitMqConsumerBackgroundService(services, mapping, subscriber.Object,
            NullLogger<RabbitMqConsumerBackgroundService>.Instance);
        await worker.StartAsync(CancellationToken.None);
        try
        {
            var handler = await registered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var context = new BonMessageContext<TestMessageEvent>(new(), "correlation", null, "", services);
            await Assert.ThrowsAsync<IOException>(() => handler(context));
            await Assert.ThrowsAsync<IOException>(() => handler(context));
            Assert.Equal(2, trace.Ids.Distinct().Count());
            Assert.Equal(2, trace.Disposals);
        }
        finally { await worker.StopAsync(CancellationToken.None); }
    }

    public sealed class Trace
    {
        public List<Guid> Ids { get; } = [];
        public int Disposals { get; set; }
    }

    public sealed class Consumer(Trace trace) : IBonMessageConsumer<TestMessageEvent>, IDisposable
    {
        private readonly Guid _id = Guid.NewGuid();
        public Task ConsumeAsync(BonMessageContext<TestMessageEvent> context, CancellationToken cancellationToken)
        {
            trace.Ids.Add(_id);
            throw new IOException("handler failure");
        }
        public void Dispose() => trace.Disposals++;
    }
}
