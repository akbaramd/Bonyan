using Bonyan.Messaging.Saga;
using Bonyan.StateMachine;
namespace Bonyan.Messaging.RabbitMQ
{
    public class RabbitMQSagaTypeAccessor
    {
        private readonly List<SagaRegistration> _sagaRegistrations = new();

        /// <summary>
        /// Registers a saga type and its associated queue name.
        /// </summary>
        public void AddSaga(Type sagaType, Type instanceType, string queueName)
        {
            ArgumentNullException.ThrowIfNull(sagaType);
            ArgumentNullException.ThrowIfNull(instanceType);
            RabbitMqRoutingKey.ValidateQueue(queueName);
            if (!typeof(IStateInstance).IsAssignableFrom(instanceType) || instanceType.IsAbstract ||
                instanceType.GetConstructor(Type.EmptyTypes) is null ||
                !typeof(BonMessagingSagaMachine<>).MakeGenericType(instanceType).IsAssignableFrom(sagaType) || sagaType.IsAbstract)
                throw new ArgumentException("Saga and state types must form a concrete compatible pair.");
            if (_sagaRegistrations.Exists(x => x.SagaType == sagaType || string.Equals(x.QueueName, queueName, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException($"Saga {sagaType.Name} is already registered.");

            _sagaRegistrations.Add(new SagaRegistration
            {
                SagaType = sagaType,
                InstanceType = instanceType,
                QueueName = queueName
            });
        }

        /// <summary>
        /// Retrieves all saga registrations.
        /// </summary>
        public IEnumerable<SagaRegistration> GetAllSagas() => _sagaRegistrations.ToArray();

        public class SagaRegistration
        {
            public required Type SagaType { get; init; }
            public required Type InstanceType { get; init; }
            public required string QueueName { get; init; }
        }
    }
}
