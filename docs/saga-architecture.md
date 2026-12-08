# Durable Saga architecture

A saga is a stateful business workflow, not a distributed ACID transaction.
The durable execution adapter owns the technical transaction and message
deduplication; application code defines transitions and compensating actions.

## Application setup

Use the application's existing relational context:

    public sealed class BusinessDbContext(DbContextOptions<BusinessDbContext> options)
        : BonDbContext<BusinessDbContext>(options), IBonSagaDbContext
    {
        public DbSet<BonOutboxMessage> OutboxMessages => Set<BonOutboxMessage>();
        public DbSet<BonInboxMessage> InboxMessages => Set<BonInboxMessage>();
        public DbSet<BonSagaInstance> SagaInstances => Set<BonSagaInstance>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.ConfigureBonSaga();
        }
    }

Register the framework context normally, use the BonMessagingOutboxModule (or
AddOutbox), then call services.AddEntityFrameworkSaga<BusinessDbContext>().
This registers the matching EF inbox, outbox store and saga executor.

    rabbit.ConfigureSaga<OrderSaga, OrderState>("orders.workflow");

Use a stable queue key and stable correlation ID across deployments. Use GUID
message IDs, maintained across redeliveries. The queue key is the logical saga
identity; changing it creates a different workflow namespace. Do not reuse the
same queue key for different sagas. Events sharing a simple CLR type name must
not be registered on the same saga's generated queue.

Example definition (event contracts and business behavior belong to the app):

    public sealed class OrderState : IStateInstance
    {
        public string State { get; set; } = "Initial";
    }

    public sealed class OrderSaga : BonMessagingSagaMachine<OrderState>
    {
        public OrderSaga()
        {
            DefineEvent<OrderSubmitted>();
            Initially(OnEvent<OrderSubmitted>()
                .Publish((_, _) => new ReserveInventory())
                .Finalize());
        }
    }

Multiple Then/ThenAsync/Publish/Send actions execute in registration order.
Awaitable actions finish before transitions and before commit. Failures propagate.
An invalid state/event fails rather than silently acknowledging the delivery.
DuringAny defines a fallback; a state-specific handler takes precedence.

## Persistence and concurrency

The inbox receipt, versioned saga row, application changes and outgoing outbox
records use one physical database transaction. The state table is keyed by
(SagaKey, CorrelationId) with Version as an optimistic concurrency token.
The saga key is stored as the SHA-256 hash of the configured logical key.
A competing update or initial insert can lose the race; that transaction
rolls back and the broker redelivers the message. There is no global process lock.
An already committed receipt suppresses repeated handling. A failed operation
does not consume its message ID. The RabbitMQ consumer acknowledges only after
commit. Durable registration fails closed without an executor; the old
IBonStateStore / BonInMemoryStateStore remains a legacy standalone API, not the
distributed saga backend.

Configure the broker's retry/dead-letter policy and see durable-messaging.md.
The transactional outbox supports one-way events and requests, not synchronous
request/reply. Durable saga handlers must use enlisted data changes and the
transactional message bus; external side effects require their own idempotency
or compensation. State transitions and compensation logic are application-owned.
There is no global ordering across distinct event queues, or exactly-once
transport delivery. Applications must define how to handle out-of-order events.
Completed saga rows and receipts are retained; choose an explicit retention
policy consistent with replay windows.

## Upgrade

Stop existing saga consumers, back up data and apply the owning application's
reviewed EF migration. ConfigureBonSaga adds the SagaInstances table, composite
primary key, concurrency version and UpdatedAtUtc index as well as inbox/outbox
model configuration. No production migration is executed by the framework.
Prior in-memory state is not automatically recovered; migrate existing persisted
custom state explicitly if appropriate. Run all consumers on the new version
together. The durable executor requires inbox/outbox and saga in the same context.
