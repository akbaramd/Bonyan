using Bonyan.Messaging.Abstractions;
using Bonyan.Messaging.RabbitMQ;
using Bonyan.Messaging.RabbitMQ.HostedServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Bonyan.Messaging.Outbox.Tests;

public sealed class ConsumerScopeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MessageContextResolvesBusFromConsumerExecutionScope(bool inboxEnabled)
    {
        var registered = new TaskCompletionSource<Func<BonMessageContext<TestMessageEvent>, Task>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var subscriber = new Mock<IBonMessageSubscriber>();
        subscriber.Setup(s => s.Subscribe<TestMessageEvent>("scope-test", It.IsAny<Func<BonMessageContext<TestMessageEvent>, Task>>(), false))
            .Callback<string, Func<BonMessageContext<TestMessageEvent>, Task>, bool>((_, handler, _) => registered.TrySetResult(handler));
        var mappings = new RabbitMQCosnumerTypeAccessor();
        mappings.AddMapping(typeof(ScopedConsumer), "scope-test");
        var registrations = new ServiceCollection()
            .AddScoped<ScopeProbe>()
            .AddScoped<IBonMessageBus>(sp => sp.GetRequiredService<ScopeProbe>().Bus.Object)
            .AddTransient<ScopedConsumer>();
        if (inboxEnabled) registrations.AddSingleton<IBonMessageInbox, ScopedInbox>();
        await using var services = registrations.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var worker = new RabbitMqConsumerBackgroundService(services, mappings, subscriber.Object,
            NullLogger<RabbitMqConsumerBackgroundService>.Instance);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await worker.StartAsync(deadline.Token);
        try
        {
            var handler = await registered.Task.WaitAsync(deadline.Token);
            await using var transport = services.CreateAsyncScope();
            var probe = transport.ServiceProvider.GetRequiredService<ScopeProbe>();
            await handler(new BonMessageContext<TestMessageEvent>(new(), "correlation", null, "", transport.ServiceProvider,
                Guid.NewGuid(), deadline.Token));
            probe.Bus.Verify(b => b.PublishAsync(It.IsAny<IMessageEvent>(), It.IsAny<CancellationToken>()), Times.Never);
        }
        finally { await worker.StopAsync(deadline.Token); }
    }

    private sealed class ScopeProbe
    {
        public Mock<IBonMessageBus> Bus { get; } = new();
    }

    private sealed class ScopedConsumer(ScopeProbe probe) : IBonMessageConsumer<TestMessageEvent>
    {
        public async Task ConsumeAsync(BonMessageContext<TestMessageEvent> context, CancellationToken cancellationToken)
        {
            Assert.Equal(cancellationToken, context.CancellationToken);
            await context.PublishAsync(new TestMessageEvent(), cancellationToken: cancellationToken);
            probe.Bus.Verify(b => b.PublishAsync(It.IsAny<IMessageEvent>(), cancellationToken), Times.Once);
        }
    }

    private sealed class ScopedInbox(IServiceScopeFactory factory) : IBonMessageInbox
    {
        public async Task<bool> ExecuteAsync(string consumerKey, Guid messageId,
            Func<IServiceProvider, CancellationToken, Task> handler, CancellationToken cancellationToken = default)
        {
            await using var scope = factory.CreateAsyncScope();
            await handler(scope.ServiceProvider, cancellationToken);
            return true;
        }
    }
}
