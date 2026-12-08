using Bonyan.Domain;
using Bonyan.EntityFrameworkCore;
using Bonyan.Messaging.Abstractions;
using Bonyan.UnitOfWork;
using Newtonsoft.Json;

namespace Bonyan.Messaging.OutBox;

/// <summary>Persists distributed messaging events in the owning EF transaction, without contacting the broker.</summary>
public sealed class EfCoreOutboxEventDispatcher<TDbContext>(EfCoreOutboxStore<TDbContext> store)
    : IBonUnitOfWorkEventDispatcher where TDbContext : IBonOutBoxDbContext
{
    public bool SupportsTransactionalOutbox => true;

    public bool CanDispatch(UnitOfWorkEventRecord record, BonUnitOfWorkEventChannel channel) =>
        channel == BonUnitOfWorkEventChannel.Distributed && record.UseOutbox && record.EventData is IMessageEvent;

    public Task DispatchAsync(UnitOfWorkEventRecord record, BonUnitOfWorkEventChannel channel,
        CancellationToken cancellationToken = default)
    {
        if (!CanDispatch(record, channel))
            throw new InvalidOperationException("Only distributed messaging events can be stored in this outbox.");

        var message = (IMessageEvent)record.EventData;
        var type = message.GetType();
        if (string.IsNullOrWhiteSpace(message.CorrelationId))
            message.CorrelationId = Guid.NewGuid().ToString();
        return store.AddAsync(BonOutboxMessage.Create("*", JsonConvert.SerializeObject(message),
            type.AssemblyQualifiedName!, JsonConvert.SerializeObject(message.Headers ?? new Dictionary<string, object>()),
            null, message.CorrelationId), cancellationToken);
    }
}
