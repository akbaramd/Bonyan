using Bonyan.Messaging.Abstractions;
using Bonyan.StateMachine;

namespace Bonyan.Messaging.Saga;

/// <summary>Executes one durable saga delivery. Implementations must atomically persist state, receipt and outgoing messages.</summary>
public interface IBonSagaExecutor
{
    Task<bool> ExecuteAsync<TSaga, TInstance, TEvent>(string sagaKey, BonMessageContext<TEvent> context,
        CancellationToken cancellationToken = default)
        where TSaga : BonMessagingSagaMachine<TInstance>
        where TInstance : class, IStateInstance, new()
        where TEvent : class;
}
