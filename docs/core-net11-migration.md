# Core / ASP.NET Core boundary and .NET 11 migration

## Design rules

- Bonyan is host-independent: module discovery, dependency graph, lifecycle, plugin loading, DI integration and generic hosting contracts. It must not reference ASP.NET Core.
- Bonyan.AspNetCore owns WebApplication, middleware and the web-specific phases. Ordinary web infrastructure libraries use the .NET SDK with the ASP.NET Core framework reference; only actual web hosts and Razor libraries require the Web/Razor SDK.
- Declare module dependencies with attributes or DependOn. Discovery respects both; a module is not recreated for runtime DI.
- Module construction happens before the final runtime container exists. Constructor dependencies must be pre-registered instances; runtime dependencies belong in lifecycle contexts.
- A host supplies its final provider. Configuration contexts own their temporary providers; initialization contexts borrow the runtime provider. Do not retain runtime services from a configuration provider.
- XML summaries document public contracts, ownership and important invariants. Comments explain non-obvious decisions, not the next line of code. Use SOLID and composition where they solve a real problem, not to manufacture abstractions.
- Use the language version selected by the target framework; avoid preview features and mechanical syntax rewrites.

## SDK and validation

The stable SDK is 11.0.100, pinned in global.json with latestPatch roll-forward. All 93 tracked project files target net11.0. Framework/ASP.NET Core/EF Core packages use 11.0.0; JWT references are aligned to 8.19.2. System.Linq.Dynamic.Core is updated to 1.8.0. The NuGet publishing workflow reads global.json, and the independent CI workflow builds and tests without publishing.

Run from the repository root:

    dotnet restore Bonyan.sln
    dotnet build Bonyan.sln --no-restore
    dotnet test Bonyan.sln --no-build --no-restore
    dotnet test Framework/Tests/Bonyan.ArchitectureTests/Bonyan.ArchitectureTests.csproj

Latest hardening verification: solution build succeeded with 0 errors and 166 warnings, 133 solution tests passed, and 5 separately executed architecture tests passed. Core, web and AutoMapper test projects contain 42, 7 and 2 tests respectively, including actual HTTP hosting. NuGet vulnerability audit (including transitive packages) reported no vulnerable packages in all 80 solution projects. The stable SDK 11.0.100 was verified through the normal dotnet command.

## Lifecycle and dependency resolution invariants

- Each application attaches one runtime provider. Successful initialization is idempotent and concurrent initialization/shutdown calls are serialized. An application that has stopped or failed initialization must not be restarted; create a new application instead.
- All pre-initialize hooks run in dependency order, followed by initialize and post-initialize in the same order. Shutdown runs in reverse order for modules whose pre-initialize phase was entered.
- Initialization failure or cancellation triggers compensating shutdown with a non-canceled token. Cleanup failures are attached to the original exception; shutdown continues across module failures.
- ASP.NET Core runs module shutdown after hosted services stop, while its provider remains available. A failed web phase also invokes compensating shutdown before provider disposal. For standalone applications, use await using on BonModularityApplication to stop modules before disposing the provider, or call IBonModuleShutdown.ShutdownModulesAsync explicitly before provider disposal. Lifecycle hooks must not recursively invoke application initialization or shutdown.
- Failed configuration restores the caller's service registrations. This does not undo external effects of user-defined hooks or mutation of pre-existing objects. Keep configuration declarative and perform runtime work in initialization hooks.
- Lazy service resolution caches one value per type and key. Optional keyed lookup returns null for missing keys; required lookup throws. A fallback factory can fill a cached miss exactly once under concurrent access.
- Early, empty discovery must not freeze the assembly/type cache. Architecture tests now scan filenames rather than excluding every DLL in a test-project directory. The explicit core boundary test requires the core assembly to be discovered; plugin-specific rules still require plugin assemblies to be included in their scan.

## Core registration and metadata contracts

- Module metadata owns read-only, deduplicated snapshots. Module descriptor assembly arrays are returned as copies; dependency edges are identified by module type rather than object identity.
- A nonempty dependency graph must contain the declared root. Topological ordering never moves the root after a dependent module; cycle diagnostics include the closed path once.
- The service manager is registered before building phase configuration providers. Existing callbacks that replace the manager remain supported, but should use the original manager to keep configuration snapshots consistent.
- Health registration is concurrent; status evaluation runs over a snapshot without holding a registry lock or blocking registration. Callback failures still propagate to the caller.
- Singleton-instance lookup follows the last unkeyed registration and never treats keyed registrations as ordinary instances.
- Caller-supplied module and service instances remain externally owned. Bootstrap-created modules are tracked separately and disposed once in reverse dependency order after successful discovery; factory-created services retain normal container ownership. Startup failure disposes owned modules even before a runtime container exists.
- Type and file plugin sources defensively copy their arrays. Explicit manifests must be valid and list existing relative DLL paths inside the manifest directory. Folder discovery ignores non-managed DLLs, clears previous manifest results and deduplicates types. Discovery failures are reported rather than silently dropping modules. Path validation is not a security sandbox; plugins still execute in the default load context and must be trusted.
- The custom Autofac registration implementation has the same public type name as its upstream counterpart. The tests use Bonyan's public provider factory; resolving the type-name conflict requires a separate compatibility decision.

## Interception and activation contracts

- The synchronous interceptor pipeline preserves its return value, and Task and ValueTask signatures are awaited before post-invocation logic. ValueTask results and asynchronous exceptions have regression coverage.
- Automatic property injection preserves explicitly set values and honors the existing DisablePropertyInjection attribute.
- Activation callbacks distinguish keyed registrations from unkeyed registrations; callbacks registered by service type continue to match all keys.
- Web application builders are single-use; failed host construction and initialization release bootstrap-owned resources.

## Remaining compatibility and release risks

- The main solution contains 80 projects. Thirteen tracked projects are outside it. All were retargeted, but not all build: legacy Novino uses removed Identity/lifecycle APIs; the two ModulesOld AdminLte projects and WebApp.Demo reference missing project paths; the old MVC template requests a Bonyan package not published at its requested stable version. Old templates consume previously published packages and are not validated as a complete migrated application.
- Standalone notification domain, messaging abstractions and the template packaging project built separately.
- AutoMapper 17.0.0 replaces the vulnerable 13.0.1 dependency. AutoMapper 15+ uses changed licensing terms; application owners must obtain an appropriate license before production use. Configure the key through the application configuration path AutoMapper:LicenseKey (environment variable AutoMapper__LicenseKey), or a module configurator. No key is committed, and no licensing warnings are suppressed. The audit is a point-in-time check against configured NuGet sources, not a production security guarantee.
- Existing nullable/analysis warnings remain. No warning suppression was added for this migration.
- The SDK was verified at the user-local Bonyan/dotnet directory on the development machine. Standard dotnet and IDE discovery require SDK 11 to be visible to those tools.
- Generated plugin DLL/PDB artifacts and user IDE settings are excluded from source commits. They must be regenerated for the new runtime.
