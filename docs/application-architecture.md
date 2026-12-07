# Application contracts and use-case services

Release line: 2.0.0-beta.1; .NET 11, C# 15.

## Boundary

Bonyan.Application.Contracts is intentionally named Contracts. It contains consumer-facing service signatures, DTOs, operation results and remote API metadata. It references Domain.Abstractions for shared audit and pagination data contracts. It does not expose server-side DI, current user, tenant, validation interceptors, UnitOfWork or a mapping engine in the service interface.

BonApplicationService is an optional abstract server-side base, retaining validation and UoW marker interfaces and ambient services for existing consumers. Prefer constructor injection for business-specific dependencies. The base mapper property uses Bonyan.ObjectMapping.IBonObjectMapper. BonAutoMapperModule provides the default adapter via TryAdd; an application can register an alternative mapper. AutoMapper remains a default module dependency and the existing engine-specific mapping extensions remain available. It is not a completely optional package yet.

Remote service annotations deliberately describe the HTTP convention, without referencing ASP.NET Core. HTTP exposure and authorization policy belong to the transport and security modules.

## Contracts and outcomes

- All generic CRUD contract methods accept optional CancellationToken arguments. Custom implementations and overrides must update their signatures. The generic implementation propagates tokens to repository operations, and minimal endpoints forward request cancellation.
- CRUD list and detail DTO generic arguments are no longer reversed. Create and update return the detail DTO, list returns the list DTO.
- ServiceResult preserves the existing JSON property names and can round-trip with System.Text.Json. Constructor and fluent operations reject contradictory success/error states. Collection inputs are snapshotted. Aggregate preserves child results and combines repeated validation fields. Failure Map and Bind preserve metadata without running callbacks. Mapping success preserves metadata; binding success adopts the returned operation's result. The failed generic Result remains the default value for wire compatibility: consumers must check IsSuccess or TryGetResult before reading it. An untyped successful result cannot be converted into a typed result without a value.
- ServiceResult no longer contains legacy ISerializable or logger-dependent APIs. Log at the use-case or transport boundary, not in DTOs.
- BonApplicationException uses BonApplicationErrorKind rather than HttpStatusCode. ASP.NET Core maps the kind to HTTP status. Entity-not-found exceptions preserve the inner exception. The default 500 response does not return the internal exception message.
- Audit DTOs carry timestamps and deletion state, without domain mutation methods or manufactured creation/modification timestamps.

## Read and write semantics

- Detail, update and delete use explicit nullable lookup; missing entities return a NotFound failure before mutation. Unexpected exceptions and cancellation are propagated, not returned as business failures.
- Repository execution is provider-neutral at the application boundary. Pagination defaults to 20 items, accepts zero for an empty page, rejects negative values and limits page size to 1000. Override ApplySorting for business-specific ordering; default ordering is by identity.
- Reads use the read-only repository. Writes use the writable repository and flush via autoSave so generated keys can be mapped to output. This is not a commit of an ambient transaction. Generic reads request a nontransactional UoW; transaction policy for an existing ambient UoW remains unchanged.
- The generic update rejects a changed identity or tenant. The surrounding UoW is responsible for rolling back failed operations; mapping can still mutate tracked state before throwing. For aggregates with real invariants, override mapping/operations and call domain behavior or domain managers. Generic CRUD does not guarantee domain rules or authorization automatically.
- Identity application CRUD reuses the generic read pipeline, while writes continue to use identity domain managers. Manager contracts do not all accept cancellation; those calls still need a later migration.

## Validation integration

The default DataAnnotations contributor is now registered as both a concrete service and a default contributor. Validation failures retain member names and reach HTTP as a 400 response. CancellationToken arguments are excluded from DTO validation. Full recursive validation design and validation policies remain a separate task.

## Verification and release

Application.Contracts.Tests checks the boundary, result invariants, JSON, pagination validation and exceptions. Application.Tests exercises CRUD with real SQLite, custom mapping, cancellation, identity guard, validation, HTTP error mapping and an HTTP proxy with a simulated transport. AutoMapper.Tests verifies the default adapter and custom mapper registration.

Remaining risks: the existing UoW interceptor and HTTP middleware do not universally interpret a returned failure as a rollback signal. Failure after mutation, nested/reserved UoW, commit ordering and real host-level authorization must be addressed in the corresponding modules before a production release. The tests do not certify every business-specific application service or all external consumers.
