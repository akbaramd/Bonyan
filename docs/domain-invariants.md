# Domain contracts and invariants

The Domain projects target .NET 11 with the SDK's default C# 15.0 compiler. Modern syntax is used where it makes invariants explicit, not as a requirement to use every language feature.

## Design

- Domain.Abstractions contains domain contracts and the shared event marker dependency on Bonyan core.
- Domain contains entity, aggregate, value-object, enumeration, specification and factory implementations. MultiTenant and UnitOfWork remain explicit framework integration dependencies. No persistence provider or mediator is referenced.
- A domain service may implement IBonDomainService directly and use constructor injection. BonDomainService is an optional convenience for framework-integrated services.
- Entity Framework Core owns materialization, query execution, value conversion and event handoff. Application consumes the domain repository contract.

## Identity and values

- An assigned entity identity consists of the concrete entity type, tenant and key. Distinct transient entities are unequal. Composite-key entities must return null from GetKey until their complete key is assigned and return a value-equal composite key afterwards.
- Nonpositive int and long keys retain the framework's existing unassigned/temporary-key convention. Strong identifiers constructed without a value are also unassigned. Explicit identity constructors and identifier generators reject unassigned keys.
- TrySetId never replaces an assigned identity. DisableIdGenerationAttribute can opt out at the class or property level when the check is enabled.
- An entity's Id and tenant must not change after it is placed into a hash collection. The setters remain available for materialization and framework conventions.
- BusinessId.Value is init-only and rejects null, default and blank strings. Generic factories, scalar TypeConverter and JSON round trips are supported. The parameterless constructor is retained for serializer and generic factory compatibility.
- Value objects compare their declared equality components and concrete type. Derived classes must use immutable components or provide appropriate snapshots. Clone is intentionally shallow.
- Enumeration catalogs are cached as read-only collections and frozen lookup dictionaries. Duplicate IDs or case-insensitive names fail discovery. Aliases referencing the same constant are permitted. Unknown persisted IDs fail materialization rather than falling back to another value.

## Aggregate lifecycle and events

- Keyed and unkeyed aggregates share ordered pending-event semantics. DomainEvents returns a snapshot, not a mutable or live collection.
- Implementations of IBonAggregateRoot must support AcknowledgeEvent, which removes exactly one occurrence of the specified event instance.
- Audit timestamps use UTC. Creation is initialized consistently and preserved during persistence. ModifiedAt is initially null. SoftDelete is idempotent and Restore clears deletion metadata. The public audit setters remain available to persistence and import code.
- SaveChanges and its synchronous/asynchronous overloads run the same audit and event pipeline. SaveChangesOnDbContextAsync is an explicit raw EF bypass.
- Events are acknowledged after successful handoff to the ambient unit of work or successful direct dispatch. Failed database saves do not acknowledge pending events; events raised during dispatch remain pending for a subsequent save. Direct dispatch after database save is not durable or exactly-once. A transaction/outbox and idempotent handlers are necessary where those guarantees matter.
- SoftDelete/Restore are explicit domain operations; Repository.DeleteAsync still performs a hard delete. No automatic hard-to-soft delete conversion was introduced.

## Repository and specification

- Every repository operation accepts an optional CancellationToken. Custom implementations must update their signatures. The EF implementation passes the token into provider creation and query/save APIs.
- Find returns null on absence. Get throws KeyNotFoundException. FindOne/GetOne return the first match; they do not enforce uniqueness.
- Queryable access remains a deliberate scope-bound advanced API. Prefer materialized repository operations. autoSave flushes the current unit of work, not its transaction.
- Page input and sort settings are validated and init-only. Page results own a read-only snapshot of the returned collection. Zero take requests an empty page. Provide stable ordering for repeatable paging.
- SortBy is a public property path, not an arbitrary Dynamic LINQ expression. Invalid paths/directions fail.
- BonPredicateSpecification composes And/Or/Not using expression trees and supports in-memory evaluation. It does not insert compiled delegates into provider queries.
- Specification contexts compose queries only. Use ApplyOrderBy/ThenBy and their descending variants; finish ordering or include chains before modifying the query again. Count/Exists accept either predicates or specifications.
- Removed the unused ApplyGroupBy, ApplyMax and ApplyMin context methods. Grouping and scalar aggregates change the result shape or execute a query; implement such projections in the appropriate read repository instead.

## Business outcomes

- BonDomainResult failures require a nonblank error message and code. Success cannot contain errors.
- BonDomainResult<T>.Value throws BonDomainException on failure; use TryGetValue or check IsSuccess first. A successful nullable result may intentionally contain null.
- BonDomainException has immutable error metadata and optional InnerException. Domain results are business outcomes, not HTTP DTOs.
- EntityFactory.Initialize is protected, and Create now runs initialize, configure, validate in that order. Existing custom factories must adapt their override visibility.

## Compatibility and scope

These contract changes are part of the coordinated 2.0.0 prerelease and are not binary-compatible with earlier packages. No legacy forwarding aliases are introduced. Application-layer redesign, additional persistence providers, business-specific invariants and distributed concurrency guarantees are separate concerns.
