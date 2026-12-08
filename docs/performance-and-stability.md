# Performance and stability gates

## Reproducible tests

Run the exact line and branch coverage gate for the Bonyan.UnitOfWork assembly:

    ./scripts/test-unit-of-work-coverage.ps1

It requires all instrumented lines and branches to execute, with no production
type exclusions. It collects Debug coverage because optimized IL may differ.
Coverage is a regression signal, not proof of correctness.

Run the concurrent independent-owner workload in Release:

    dotnet test Framework/Tests/Bonyan.UnitOfWork.Tests -c Release --filter Category=Stress --logger "console;verbosity=detailed"

Default workload: 20,000 owners, 8 lanes, nested participation, commit and rollback,
and assertions on ownership, cleanup and ambient state. Set
BONYAN_STRESS_UOW_OPERATIONS for a different workload (1,000 to 100,000).

For the end-to-end stress workload use dedicated PostgreSQL and RabbitMQ test
services and set BONYAN_TEST_POSTGRESQL and BONYAN_TEST_RABBITMQ_URI. The fixture
creates its own database and unique queues. Do not use production services.

    dotnet test Framework/Tests/Bonyan.Messaging.Outbox.Tests -c Release --filter Category=Stress --logger "console;verbosity=detailed"

BONYAN_STRESS_SAGA_MESSAGES (default 120, range 20-2,000) selects the workload.
BONYAN_STRESS_OUTBOX_CONCURRENCY (default 4, range 1-16) selects per-worker lanes.
BONYAN_STRESS_NO_POOLING=1 disables pooling for a diagnostic comparison.
The test uses two independent application containers, two RabbitMQ connections,
a shared real PostgreSQL database and two outbox workers. It sends a duplicate
for every fourth message and verifies committed saga versions, unique receipts,
unique output IDs, no observed output duplicates and an empty outbox.
It reports throughput and p50/p95/p99 end-to-end latency. The send burst creates
a queue, so these percentiles include backlog, not just individual handler time.

CI runs Release stress workloads and rejects skipped integration tests, with
coverage and integration reports retained as artifacts. Timeouts bound deadlocks
and stalled runs; hardware-dependent throughput is reported rather than enforced
as an arbitrary universal SLA.

## Performance tuning

    services.Configure<BonOutboxDeliveryOptions>(options =>
    {
        options.BatchSize = 100;
        options.MaxConcurrentDeliveries = 4;
        options.PollInterval = TimeSpan.FromMilliseconds(100);
    });

The default concurrency is one to preserve custom producer/store compatibility.
Use greater concurrency only with thread-safe stores and producers (the built-in
EF store and RabbitMQ producer support this). Each lane obtains a fresh claim
and separate persistence scopes; it never shares a DbContext or pre-leases a
waiting batch. A full batch immediately continues instead of sleeping.
An empty/short batch waits the configured poll interval. Ordering is not
guaranteed across lanes or multiple nodes. RabbitMQ's producer still serializes
publisher confirms on each channel; use independent instances across hosts
rather than removing confirmation safety. Connection pooling is a database
provider configuration, not something the framework overrides.

## Local measurement

Release build, local Docker RabbitMQ 4.2 and PostgreSQL 17, 500 unique saga
deliveries plus 125 duplicate input messages, two hosts and two outbox workers.
No observed duplicate outputs in either pooled run:

| Pooling | Lanes per worker | Messages/s | P50 ms | P95 ms | P99 ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| Off (earlier diagnostic run) | 1 | 35.57 | 7291.94 | 12702.75 | 13160.61 |
| On | 1 | 84.89 | 3138.73 | 5036.90 | 5185.42 |
| On | 4 | 112.18 | 2189.16 | 3587.22 | 3708.29 |

These are single local observations, not a statistically rigorous benchmark or
production SLA. The first run uses a different connection configuration, so
compare the two pooled runs for the concurrency effect. Independent OS-process
failover, broker cluster partition/replication and long-duration soak testing
remain separate operational validation tasks.

The local Release owner-only workload recorded 20,000 operations across eight
lanes, 18,000 commits and 2,000 rollbacks: 297,414.58 operations/s, p50 0.0087 ms,
p95 0.0175 ms and p99 0.0479 ms. This is an in-process scope/lifecycle test with
fake transaction APIs, not real database transaction throughput. Coverage
measurement recorded 1,034/1,034 lines and 464/464 branches, with 85 passing cases.
## Recovery and larger workload

The independent-owner Release stress test also passed with 100,000 operations
and eight lanes: 90,000 commits, 10,000 rollbacks, 326,615 operations/s,
p95 0.0252 ms, p99 0.0879 ms. Transaction APIs are test doubles.

A 2,000-saga Release run (plus 500 duplicate input deliveries) against actual
RabbitMQ 4.2 and PostgreSQL 17 completed with two application containers and
four outbox lanes each: 131.38 messages/s, p95 11,256.42 ms, p99 11,673.19 ms,
zero observed output duplicates and an empty outbox. This is a burst workload;
it measures queueing latency, not a latency SLA.

The recovery tests close a real AMQP connection after saga commit and before
ACK, then verify redelivery to another application container does not create
another committed state change or outbox record. A separate test closes the
publisher connection, verifies durable retry state, and uses a replacement
producer to deliver with the original stable ID. Neither test claims automatic
reconnection after an explicit application Abort, independent OS process crash
coverage or three-node broker quorum failover.

The migration tests now generate and execute schema changes on SQLite, SQL
Server and PostgreSQL, verify legacy outbox data survives, and verify inbox
uniqueness and saga version mapping. They do not execute migrations against
existing user databases.

Scope regression tests verify the consumer's injected scoped bus and the bus
used by its message context resolve from the same execution scope, both with
and without inbox execution. The transport context has a short independent
scope; a transactional consumer receives a context rebuilt in the inbox owner
scope with the linked shutdown and timeout token.

Long-duration resource/soak testing and broker cluster/partition testing require
a dedicated capacity environment. Do not start a resource-intensive cluster
alongside unrelated user workloads on a constrained Docker host.
