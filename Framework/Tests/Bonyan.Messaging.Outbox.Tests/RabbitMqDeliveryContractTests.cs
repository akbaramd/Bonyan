using System.Text;
using Bonyan.Messaging;
using Bonyan.Messaging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Bonyan.Messaging.RabbitMQ;
using Moq;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Xunit;

namespace Bonyan.Messaging.Outbox.Tests;

public sealed class RabbitMqDeliveryContractTests
{
    [Fact]
    public async Task MandatoryReturnFailsEvenWhenBrokerConfirms()
    {
        var channel = CreateChannel(out var connection, out _);
        channel.Setup(model => model.WaitForConfirmsOrDie(It.IsAny<TimeSpan>()))
            .Callback(() => channel.Raise(model => model.BasicReturn += null, new BasicReturnEventArgs()));
        using var producer = new RabbitMqProducer(connection.Object);

        await Assert.ThrowsAsync<InvalidOperationException>(() => producer.PublishAsync("*", new TestMessageEvent()));
        channel.Verify(model => model.WaitForConfirmsOrDie(TimeSpan.FromSeconds(15)), Times.Once);
    }

    [Fact]
    public async Task ConfirmFailurePropagatesWithoutReportingSuccess()
    {
        var channel = CreateChannel(out var connection, out _);
        channel.Setup(model => model.WaitForConfirmsOrDie(It.IsAny<TimeSpan>())).Throws(new IOException("no confirm"));
        using var producer = new RabbitMqProducer(connection.Object);
        await Assert.ThrowsAsync<IOException>(() => producer.PublishAsync("*", new TestMessageEvent()));
    }

    [Fact]
    public async Task PublicationPreservesStableOutboxIdAndChecksCancellation()
    {
        var channel = CreateChannel(out var connection, out var properties);
        using var producer = new RabbitMqProducer(connection.Object);
        var id = Guid.NewGuid().ToString("D");
        await producer.PublishAsync("*", new TestMessageEvent(), new Dictionary<string, object>
        {
            ["Bonyan.OutboxMessageId"] = id
        });
        Assert.Equal(id, properties.Object.MessageId);
        Assert.True(properties.Object.Persistent);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            producer.PublishAsync("*", new TestMessageEvent(), cancellationToken: new CancellationToken(true)));
        channel.Verify(model => model.WaitForConfirmsOrDie(It.IsAny<TimeSpan>()), Times.Once);
    }

    [Fact]
    public async Task RetryRecreatesFailedChannelAndIgnoresStaleReturns()
    {
        var first = CreateChannel(out var connection, out _);
        var second = CreateChannel(out _, out _);
        connection.SetupSequence(value => value.CreateModel()).Returns(first.Object).Returns(second.Object);
        first.Setup(model => model.WaitForConfirmsOrDie(It.IsAny<TimeSpan>())).Throws(new IOException("channel closed"));
        second.Setup(model => model.WaitForConfirmsOrDie(It.IsAny<TimeSpan>()))
            .Callback(() => first.Raise(model => model.BasicReturn += null, new BasicReturnEventArgs()));
        using var producer = new RabbitMqProducer(connection.Object);
        await Assert.ThrowsAsync<IOException>(() => producer.PublishAsync("*", new TestMessageEvent()));
        await producer.PublishAsync("*", new TestMessageEvent());
        first.Verify(model => model.Dispose(), Times.Once);
        connection.Verify(value => value.CreateModel(), Times.Exactly(2));
    }

    [Fact]
    public async Task BroadcastAndDirectRoutingKeysCannotOverlap()
    {
        var channel = CreateChannel(out var connection, out _);
        using var services = new ServiceCollection().AddSingleton(Mock.Of<IBonMessageBus>()).BuildServiceProvider();
        using var subscriber = new RabbitMqSubscriber(connection.Object, services);
        using var producer = new RabbitMqProducer(connection.Object);
        subscriber.Subscribe<TestMessageEvent>("target", _ => Task.CompletedTask);

        var direct = RabbitMqRoutingKey.ForMessage("target", typeof(TestMessageEvent));
        var broadcast = RabbitMqRoutingKey.ForMessage("*", typeof(TestMessageEvent));
        Assert.NotEqual(direct, broadcast);
        Assert.DoesNotContain("*", broadcast);
        channel.Verify(model => model.QueueBind("target", BonMessagingConst.DefaultExchangeName, direct, It.IsAny<IDictionary<string, object>>()), Times.Once);
        channel.Verify(model => model.QueueBind("target", BonMessagingConst.DefaultExchangeName, broadcast, It.IsAny<IDictionary<string, object>>()), Times.Once);
        channel.Verify(model => model.QueueUnbind("target", BonMessagingConst.DefaultExchangeName,
            $"*.{typeof(TestMessageEvent).FullName}".ToLowerInvariant(), null), Times.Once);
        await producer.PublishAsync("*", new TestMessageEvent());
        channel.Verify(model => model.BasicPublish(BonMessagingConst.DefaultExchangeName, broadcast, true,
            It.IsAny<IBasicProperties>(), It.IsAny<ReadOnlyMemory<byte>>()), Times.Once);
        Assert.Throws<ArgumentException>(() => subscriber.Subscribe<TestMessageEvent>("*", _ => Task.CompletedTask));
    }

    [Fact]
    public async Task SubscriberAcknowledgesOnlySuccessfulHandlingAndPreservesMessageId()
    {
        var channel = CreateChannel(out var connection, out var properties);
        using var services = new ServiceCollection().AddSingleton(Mock.Of<IBonMessageBus>()).BuildServiceProvider();
        IBasicConsumer? registered = null;
        channel.Setup(model => model.BasicConsume("target", false, It.IsAny<string>(), It.IsAny<bool>(),
                It.IsAny<bool>(), It.IsAny<IDictionary<string, object>>(), It.IsAny<IBasicConsumer>()))
            .Callback<string, bool, string, bool, bool, IDictionary<string, object>, IBasicConsumer>((_, _, _, _, _, _, consumer) => registered = consumer)
            .Returns("tag");
        using var subscriber = new RabbitMqSubscriber(connection.Object, services);
        var id = Guid.NewGuid();
        properties.Object.MessageId = id.ToString();
        var fail = true;
        subscriber.Subscribe<TestMessageEvent>("target", context =>
        {
            Assert.Equal(id, context.MessageId);
            if (fail) throw new IOException("handler failure");
            return Task.CompletedTask;
        });
        var consumer = Assert.IsType<AsyncEventingBasicConsumer>(registered);
        await consumer.HandleBasicDeliver("tag", 1, false, "exchange", "route", properties.Object, Encoding.UTF8.GetBytes("{}"));
        channel.Verify(model => model.BasicReject(1, true), Times.Once);
        channel.Verify(model => model.BasicAck(1, false), Times.Never);
        fail = false;
        await consumer.HandleBasicDeliver("tag", 2, true, "exchange", "route", properties.Object, Encoding.UTF8.GetBytes("{}"));
        channel.Verify(model => model.BasicAck(2, false), Times.Once);
        channel.Verify(model => model.BasicReject(2, true), Times.Never);
    }

    [Fact]
    public void QuorumModeDeclaresDeadLetterAndTemporaryQueuesRemainClassic()
    {
        var channel = CreateChannel(out var connection, out _);
        using var services = new ServiceCollection()
            .AddSingleton(new BonRabbitMqConsumerOptions { UseQuorumQueues = true, DeliveryLimit = 5 })
            .BuildServiceProvider();
        using var subscriber = new RabbitMqSubscriber(connection.Object, services);
        subscriber.Subscribe<TestMessageEvent>("target", _ => Task.CompletedTask);
        subscriber.Subscribe<TestMessageEvent>("reply", _ => Task.CompletedTask, true);

        channel.Verify(m => m.QueueDeclare("target.dead", true, false, false,
            It.Is<IDictionary<string, object>>(args => (string)args["x-queue-type"] == "quorum")), Times.Once);
        channel.Verify(m => m.QueueDeclare("target", true, false, false,
            It.Is<IDictionary<string, object>>(args => (string)args["x-queue-type"] == "quorum" &&
                (int)args["x-delivery-limit"] == 5 && (string)args["x-dead-letter-routing-key"] == "target.dead" &&
                (string)args["x-overflow"] == "reject-publish")), Times.Once);
        channel.Verify(m => m.QueueDeclare("reply", false, true, true, null), Times.Once);
        channel.Verify(m => m.QueueDeclare("reply.dead", It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>(),
            It.IsAny<IDictionary<string, object>>()), Times.Never);
        Assert.Throws<ArgumentException>(() => subscriber.Subscribe<TestMessageEvent>("reserved.dead", _ => Task.CompletedTask));
    }

    [Fact]
    public void InvalidConsumerDeliveryOptionsFailBeforeChannelCreation()
    {
        var channel = CreateChannel(out var connection, out _);
        using var services = new ServiceCollection()
            .AddSingleton(new BonRabbitMqConsumerOptions { DeliveryLimit = 0 }).BuildServiceProvider();
        Assert.Throws<ArgumentOutOfRangeException>(() => new RabbitMqSubscriber(connection.Object, services));
        connection.Verify(c => c.CreateModel(), Times.Never);
    }

    private static Mock<IModel> CreateChannel(out Mock<IConnection> connection, out Mock<IBasicProperties> properties)
    {
        connection = new Mock<IConnection>();
        var channel = new Mock<IModel>();
        properties = new Mock<IBasicProperties>();
        properties.SetupAllProperties();
        connection.Setup(value => value.CreateModel()).Returns(channel.Object);
        channel.Setup(value => value.CreateBasicProperties()).Returns(properties.Object);
        return channel;
    }
}
