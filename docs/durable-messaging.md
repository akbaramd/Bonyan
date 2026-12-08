# Durable messaging configuration and rollout

## Application wiring

Keep business data, the outbox and inbox in the same relational DbContext:

    public sealed class BusinessDbContext(DbContextOptions<BusinessDbContext> options)
        : BonDbContext<BusinessDbContext>(options), IBonOutBoxDbContext, IBonInboxDbContext
    {
        public DbSet<BonOutboxMessage> OutboxMessages { get; set; } = null!;
        public DbSet<BonInboxMessage> InboxMessages => Set<BonInboxMessage>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.ConfigureBonOutbox().ConfigureBonInbox();
        }
    }

Register the framework DbContext as usual, depend on the EF and messaging modules,
and configure the services in the application's configuration phase:

    services.AddEntityFrameworkOutboxStore<BusinessDbContext>();
    services.AddEntityFrameworkInbox<BusinessDbContext>();
    services.Configure<BonOutboxDeliveryOptions>(options =>
    {
        options.BatchSize = 100;
        options.MaxAttempts = 10;
        options.LeaseDuration = TimeSpan.FromMinutes(2);
        options.InitialRetryDelay = TimeSpan.FromSeconds(2);
        options.MaxRetryDelay = TimeSpan.FromMinutes(5);
    });

Use BonMessagingOutboxModule (or the messaging AddOutbox extension) to activate
the enqueue bus and worker. Configure a real IBonMessageProducer, for example
through AddRabbitMq. The inbox is opt-in. The EF outbox store requires a single
transaction. Do not mix independent database transactions in the same operation.

## Upgrade existing applications

Do not deploy the new worker over an unchanged table schema.

1. Stop all previous outbox workers and take a verified database backup.
2. Add the DbSets/model configuration above, retaining the existing table names.
3. Generate an EF migration for the owning application/provider:

       dotnet ef migrations add DurableMessagingDelivery --context BusinessDbContext

4. Review the migration SQL. It must add the six delivery fields to the existing
   outbox table (Attempts default 0, the other five nullable), retain existing rows,
   create the inbox table and its unique composite primary key, and add indexes.
   Do not accept unexpected drops or renames of business/audit columns.
5. Apply the reviewed migration using the application's deployment process.
6. Upgrade RabbitMQ producers and subscribers together. The framework now uses
   the literal broadcast prefix and removes the legacy wildcard binding.
7. Start the new workers and verify pending, leased and dead-letter counts.

No migration has been run against the user's existing databases.

## Operations

Resolve IOutboxDeliveryStore for admin tooling. GetDeadLettersAsync returns a
bounded snapshot. RequeueAsync(id) only transitions a dead-letter record back
to pending and retains the message identifier. Requeue only after investigating
the failure. Authorize operational access in the application, not the storage
adapter. Do not use legacy DeleteAsync as a delivery acknowledgement.

Synchronize UTC clocks across nodes. Keep inbox receipts for at least the maximum
message replay period. Monitor age of pending records, failure counts, and
dead-letter backlog. Outbox and inbox do not make external side effects atomic.

## Integration tests

The test suite uses real SQLite databases by default. To enable SQL Server tests,
set BONYAN_TEST_SQLSERVER to an authorized SQL Server test connection string.
Tests create uniquely named databases and delete them after execution.

To run the live RabbitMQ tests, set BONYAN_TEST_RABBITMQ_URI to the connection URI
of a dedicated test vhost. They declare the framework exchange and uniquely named temporary
or quorum test queues. Never use a shared production vhost for this test.

    dotnet test Framework/Tests/Bonyan.Messaging.Outbox.Tests

See unit-of-work-architecture.md for guarantees and remaining limitations.

## Broker-side poison messages

For a new deployment, opt into quorum queues:

    rabbit.ConsumerOptions.UseQuorumQueues = true;
    rabbit.ConsumerOptions.DeliveryLimit = 10;
    rabbit.ConsumerOptions.FailureDelay = TimeSpan.FromSeconds(1);

The framework creates a durable companion queue named <queue>.dead and declares
the source queue with a delivery limit, reject-publish overflow, and dead-letter
routing to the companion queue through the default exchange. The consumer rejects
failed operations with requeue=true; the broker counts failures across redeliveries.
A bounded local delay avoids a tight retry loop, but it is not a persistent delayed
delivery schedule. Temporary response queues remain classic and exclusive.

For at-least-once dead-letter transfer, configure a policy matching only the source
quorum queues. Example for a deployment whose source queues use the app. prefix:

    rabbitmqctl set_policy app-dead-letter '^app\.(?!.*\.dead$).*' '{"dead-letter-strategy":"at-least-once","overflow":"reject-publish"}' --apply-to quorum_queues

Review policy precedence and actual queue arguments in the dedicated vhost before
accepting production traffic. The application cannot assert that an operator has
applied this policy merely from AMQP queue declaration. Without it, dead-letter
transfer is normally at-most-once. Quorum replication also requires an appropriately
sized broker cluster; one-node tests do not certify high availability.

Classic queues remain the default for compatibility and may requeue indefinitely.
Existing classic queues cannot be changed to quorum by redeclaring them. Provision
new queues (using distinct names), drain/migrate old messages and coordinate routing
before switching. Never delete or purge live queues simply to resolve a declaration
conflict. A .dead suffix is reserved in quorum mode.

The CI messaging integration job provisions PostgreSQL, SQL Server and RabbitMQ
services and configures the test dead-letter policy. The job checks that at least
twelve provider/broker cases actually passed, so missing connection settings cannot
silently turn the dedicated integration run into a successful skipped run.

For a separate PostgreSQL test server, set BONYAN_TEST_POSTGRESQL to an authorized
connection string with database-create permission. The fixture generates a unique
database name and only deletes that database. The test-only Npgsql EF provider uses the same major version as EF Core. The
migration regression tests build a pre-delivery schema in isolated SQLite, SQL
Server and PostgreSQL databases, apply generated migration operations and verify
legacy data, inbox uniqueness and saga state version mapping.

For durable saga setup and migration, see saga-architecture.md. For bounded parallel
delivery, stress test configuration and measured latency, see performance-and-stability.md.
