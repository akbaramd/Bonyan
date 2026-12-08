namespace Bonyan.Messaging.RabbitMQ
{
    /// <summary>
    /// Provides access to the consumer-to-queue mappings.
    /// </summary>
    internal class RabbitMQCosnumerTypeAccessor
    {
        private readonly List<ConsumerQueueMapping> _consumerQueueMappings = new();

        /// <summary>
        /// Adds a consumer-to-queue mapping.
        /// </summary>
        public void AddMapping(Type consumerType, string queueName)
        {
            ArgumentNullException.ThrowIfNull(consumerType);
            RabbitMqRoutingKey.ValidateQueue(queueName);
            if (consumerType.IsAbstract || consumerType.ContainsGenericParameters)
                throw new ArgumentException("Consumer must be a concrete closed type.", nameof(consumerType));

            var contracts = consumerType.GetInterfaces().Count(type => type.IsGenericType &&
                type.GetGenericTypeDefinition() == typeof(Bonyan.Messaging.Abstractions.IBonMessageConsumer<>));
            if (contracts != 1) throw new InvalidOperationException("Each RabbitMQ consumer must implement exactly one message contract.");
            if (_consumerQueueMappings.Any(mapping => string.Equals(mapping.QueueName, queueName, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException($"Queue {queueName} is already mapped to a consumer.");
            _consumerQueueMappings.Add(new ConsumerQueueMapping
            {
                ConsumerType = consumerType,
                QueueName = queueName
            });
        }

        /// <summary>
        /// Gets all registered consumer-to-queue mappings.
        /// </summary>
        public IEnumerable<ConsumerQueueMapping> GetMappings()
        {
            return _consumerQueueMappings.ToArray();
        }

        /// <summary>
        /// Represents a mapping between a consumer and a queue.
        /// </summary>
        public class ConsumerQueueMapping
        {
            public required Type ConsumerType { get; init; }
            public required string QueueName { get; init; }
        }
    }
}
