namespace Bonyan.Messaging.RabbitMQ;

/// <summary>
/// Broker-owned redelivery policy. Quorum mode is opt-in because an existing classic queue
/// cannot be converted in place. Configure an at-least-once dead-letter policy on the broker.
/// </summary>
public sealed class BonRabbitMqConsumerOptions
{
    public bool UseQuorumQueues { get; set; }
    public int DeliveryLimit { get; set; } = 10;
    public TimeSpan FailureDelay { get; set; } = TimeSpan.FromSeconds(1);

    internal BonRabbitMqConsumerOptions Snapshot()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(DeliveryLimit);
        if (FailureDelay < TimeSpan.Zero || FailureDelay > TimeSpan.FromMinutes(1))
            throw new ArgumentOutOfRangeException(nameof(FailureDelay));
        return (BonRabbitMqConsumerOptions)MemberwiseClone();
    }
}
