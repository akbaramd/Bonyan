using Bonyan.EntityFrameworkCore;
using Bonyan.Messaging.Abstractions;
using Bonyan.Messaging.Saga;
using Bonyan.StateMachine;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using System.Security.Cryptography;
using System.Text;

namespace Bonyan.Messaging.OutBox;

/// <summary>
/// Uses the transactional inbox to fence duplicate deliveries and EF optimistic concurrency to
/// prevent lost saga updates. Conflicts propagate for broker redelivery; no side effects are retried implicitly.
/// </summary>
public sealed class EfCoreSagaExecutor<TDbContext>(IBonMessageInbox inbox, TimeProvider clock)
    : IBonSagaExecutor where TDbContext : IBonSagaDbContext
{
    public Task<bool> ExecuteAsync<TSaga, TInstance, TEvent>(string sagaKey, BonMessageContext<TEvent> context,
        CancellationToken cancellationToken = default)
        where TSaga : BonMessagingSagaMachine<TInstance>
        where TInstance : class, IStateInstance, new()
        where TEvent : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sagaKey);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(context.CorrelationId);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(context.CorrelationId.Length, 200);
        if (context.MessageId is not { } id || id == Guid.Empty)
            throw new InvalidOperationException("Durable sagas require a stable GUID message ID.");

        if (inbox is not EfCoreMessageInbox<TDbContext>)
            throw new InvalidOperationException("Durable sagas require the EF inbox for the same context.");

        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sagaKey)));
        return inbox.ExecuteAsync("saga:" + key, id, async (services, token) =>
        {
            if (services.GetRequiredService<IOutboxStore>() is not EfCoreOutboxStore<TDbContext> ||
                services.GetRequiredService<IBonMessageBus>() is not IBonOutBoxBus)
                throw new InvalidOperationException("Durable sagas require the transactional EF outbox bus for the same context.");

            var db = await services.GetRequiredService<IBonDbContextProvider<TDbContext>>().GetDbContextAsync(token);
            var row = await db.SagaInstances.SingleOrDefaultAsync(
                candidate => candidate.SagaKey == key && candidate.CorrelationId == context.CorrelationId, token);
            var state = row is null ? new TInstance() :
                JsonConvert.DeserializeObject<TInstance>(row.StateData) ?? throw new InvalidOperationException("Invalid persisted saga state.");
            var saga = services.GetRequiredService<TSaga>();
            var scopedContext = new BonMessageContext<TEvent>(context.Message, context.CorrelationId,
                new Dictionary<string, object>(context.Headers), context.ReplyTo, services, id, token);
            await saga.ProcessAsync(state, scopedContext, context.Message);
            token.ThrowIfCancellationRequested();
            var serialized = JsonConvert.SerializeObject(state);
            if (row is null)
                db.SagaInstances.Add(new BonSagaInstance(key, context.CorrelationId, serialized, clock.GetUtcNow().UtcDateTime));
            else
                row.Update(serialized, clock.GetUtcNow().UtcDateTime);
        }, cancellationToken);
    }
}
