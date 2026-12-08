using Bonyan.Messaging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Bonyan.Messaging;
using Bonyan.Messaging.RabbitMQ;
using RabbitMQ.Client;
using Xunit;

namespace Bonyan.Messaging.Outbox.Tests;

public sealed class RabbitMqLiveTests
{
    [LiveBrokerFact]
    public async Task BrokerConfirmsRoutableMessageAndRejectsMandatoryReturn()
    {
        var factory = new ConnectionFactory
        {
            Uri = new Uri(Environment.GetEnvironmentVariable("BONYAN_TEST_RABBITMQ_URI")!),
            DispatchConsumersAsync = true
        };
        using var connection = factory.CreateConnection();
        using var channel = connection.CreateModel();
        // This test must target a dedicated test vhost.
        channel.ExchangeDeclare(BonMessagingConst.DefaultExchangeName, ExchangeType.Topic, durable: true);
        var destination = $"bonyan-test-{Guid.NewGuid():N}";
        var queue = channel.QueueDeclare("", durable: false, exclusive: true, autoDelete: true).QueueName;
        var routingKey = $"{destination}.{typeof(TestMessageEvent).FullName}".ToLowerInvariant();
        channel.QueueBind(queue, BonMessagingConst.DefaultExchangeName, routingKey);
        using var producer = new RabbitMqProducer(connection);
        var id = Guid.NewGuid().ToString("D");
        await producer.PublishAsync(destination, new TestMessageEvent(),
            new Dictionary<string, object> { ["Bonyan.OutboxMessageId"] = id });
        var received = channel.BasicGet(queue, autoAck: true);
        Assert.NotNull(received);
        Assert.Equal(id, received.BasicProperties.MessageId);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            producer.PublishAsync($"unbound-{Guid.NewGuid():N}", new TestMessageEvent()));
    }

    [LiveBrokerFact]
    public async Task QuorumPoisonDeliveryReachesDeadLetterWithOriginalMessageId()
    {
        var factory = new ConnectionFactory
        {
            Uri = new Uri(Environment.GetEnvironmentVariable("BONYAN_TEST_RABBITMQ_URI")!),
            DispatchConsumersAsync = true
        };
        using var connection = factory.CreateConnection();
        using var channel = connection.CreateModel();
        channel.ExchangeDeclare(BonMessagingConst.DefaultExchangeName, ExchangeType.Topic, durable: true);
        var queue = $"bonyan.integration.{Guid.NewGuid():N}";
        using var services = new ServiceCollection()
            .AddSingleton(Mock.Of<IBonMessageBus>())
            .AddSingleton(new BonRabbitMqConsumerOptions
            {
                UseQuorumQueues = true, DeliveryLimit = 2, FailureDelay = TimeSpan.Zero
            }).BuildServiceProvider();
        try
        {
            using var subscriber = new RabbitMqSubscriber(connection, services);
            using var producer = new RabbitMqProducer(connection);
            subscriber.Subscribe<TestMessageEvent>(queue, _ => throw new IOException("poison message"));
            var id = Guid.NewGuid().ToString("D");
            await producer.PublishAsync(queue, new TestMessageEvent(),
                new Dictionary<string, object> { ["Bonyan.OutboxMessageId"] = id });
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            BasicGetResult? dead;
            while ((dead = channel.BasicGet(queue + ".dead", autoAck: true)) is null)
                await Task.Delay(TimeSpan.FromMilliseconds(100), deadline.Token);
            Assert.Equal(id, dead.BasicProperties.MessageId);
        }
        finally
        {
            channel.QueueDelete(queue);
            channel.QueueDelete(queue + ".dead");
        }
    }

    public sealed class LiveBrokerFactAttribute : FactAttribute
    {
        public LiveBrokerFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("BONYAN_TEST_RABBITMQ_URI")))
                Skip = "Set BONYAN_TEST_RABBITMQ_URI to a dedicated RabbitMQ test vhost.";
        }
    }
}
