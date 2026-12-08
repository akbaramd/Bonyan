namespace Bonyan.Messaging.RabbitMQ;

/// <summary>Separates broadcast from direct routes; a queue binding never uses topic wildcards.</summary>
internal static class RabbitMqRoutingKey
{
    private const string BroadcastDestination = "bonyan-broadcast";

    public static string ForMessage(string destination, Type messageType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        ArgumentNullException.ThrowIfNull(messageType);
        if (destination == "*") destination = BroadcastDestination;
        else
        {
            ValidateQueue(destination);
        }
        return $"{destination}.{messageType.FullName}".ToLowerInvariant();
    }

    public static void ValidateQueue(string queue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queue);
        if (queue.Contains('*') || queue.Contains('#') ||
            string.Equals(queue, BroadcastDestination, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Queue name must be a literal and must not use the reserved broadcast destination.", nameof(queue));
    }
}
