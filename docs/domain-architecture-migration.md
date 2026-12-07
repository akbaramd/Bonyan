# Domain and application architecture migration

Release: 2.0.0-beta.1 (breaking changes).

## Public naming

The framework packages and namespaces now use Bonyan.Domain, Bonyan.Domain.Abstractions, Bonyan.Application and Bonyan.Application.Contracts. Their module types are BonDomainModule and BonApplicationModule. Consumer projects must update references, namespaces and module dependencies together. No compatibility packages or automatic type aliases are shipped for the retired names.

## Dependency boundaries

- Domain.Abstractions references Bonyan core for the shared event marker. It does not reference EF Core, Mediator, MultiTenant, UnitOfWork, or Validation.
- Domain implements DDD building blocks. It retains explicit MultiTenant and UnitOfWork dependencies for existing tenant identity and domain-service conventions; it does not depend on EF Core, Mediator, Application, or Validation.
- Domain.Mediator connects domain-event contracts to the mediator. Domain events derive from the shared Bonyan.Events.IBonEvent marker. Application and EF Core select the default integration module, and custom dispatchers can be registered before its TryAdd registration.
- Application delegates query execution to repository contracts. EF Core does not reference Application.
- IQueryable and expression trees remain provider-neutral but intentionally expose query composition; this is not a storage-agnostic query language for arbitrary databases.

## API migration

- Use BonDomainEvent for the base event class. Both aggregate forms accept IBonDomainEvent.
- Use Bonyan.EntityFrameworkCore.Repositories for provider repository types.
- Use Bonyan.EntityFrameworkCore.Specifications.EfCoreSpecificationContext for provider-specific specification execution. Domain specifications use the IBonSpecificationContext and IBonIncludeSpecificationContext contracts. Complete nested ThenInclude chains before modifying the query again.
- Use Bonyan.EntityFrameworkCore.ValueObjects.BonBusinessIdConverter and BonValueComparers for EF conversion and tracking.
- Change tracking and current-tenant state are no longer part of IBonRepository. The EF adapter owns tracking via IEfCoreRepositoryTracking.
- Implement the new repository pagination overload for custom providers. Filter and pagination delegates must compose the query, not execute it.
- Entity equality uses exact runtime type, tenant and assigned key; do not retain transient entities in hash collections across key/tenant assignment. Business identifier values are init-only; parameterless construction is reserved for generic factories and serializers.

## Release verification

Bonyan.Upload.slnf is the explicit release manifest. Run:

    ./upload.ps1 -PackOnly

This creates a fresh staging directory, builds the release projects and validates every package identity, version and internal dependency before any publish. Framework and module packages, including the domain-event adapter and UI packages, use the common version in package.props; the project template and template dependency props match it.

A local cache can be used for offline dry runs with -PackOnly -RestoreSource; this is not an online vulnerability audit. Publishing requires NugetKey and the normal configured restore sources.

The previous generated demo plugin binaries are no longer tracked by Git; build the demo/plugin to regenerate them. Previously published versions remain unchanged on NuGet.

## Validation scope

Dedicated Domain.Abstractions, Domain and EntityFrameworkCore test projects are included in Bonyan.sln. SQLite tests exercise real query translation, nested includes, stale-chain rejection, repository pagination, strong identifiers, read-only tracking and the domain-event adapter. The template consumer build uses the produced local package feed rather than framework project references.

Legacy projects outside Bonyan.sln are not certified by these tests. The migration is a coordinated prerelease, not a production release.

For the subsequent domain contract hardening and additional breaking API changes, see [Domain contracts and invariants](domain-invariants.md).
