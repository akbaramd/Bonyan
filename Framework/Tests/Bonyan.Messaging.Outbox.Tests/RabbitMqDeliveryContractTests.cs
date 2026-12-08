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
