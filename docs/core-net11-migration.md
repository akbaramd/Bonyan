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

The stable SDK is 11.0.100, pinned in global.json with latestPatch roll-forward. All 92 tracked project files target net11.0. Framework/ASP.NET Core/EF Core packages use 11.0.0; JWT references are aligned to 8.19.2. System.Linq.Dynamic.Core is updated to 1.8.0. The NuGet publishing workflow reads global.json, and the independent CI workflow builds and tests without publishing.

Run from the repository root:

    dotnet restore Bonyan.sln
    dotnet build Bonyan.sln --no-restore
    dotnet test Bonyan.sln --no-build --no-restore
    dotnet test Framework/Tests/Bonyan.ArchitectureTests/Bonyan.ArchitectureTests.csproj

Local verification: solution restore and build succeeded, 96 solution tests passed, and 4 separately executed architecture tests passed. Core and web-specific test projects contain 9 and 5 tests respectively, including actual HTTP hosting.

## Remaining compatibility and release risks

- The main solution contains 79 projects. Thirteen tracked projects are outside it. All were retargeted, but not all build: legacy Novino uses removed Identity/lifecycle APIs; the two ModulesOld AdminLte projects and WebApp.Demo reference missing project paths; the old MVC template requests a Bonyan package not published at its requested stable version. Old templates consume previously published packages and are not validated as a complete migrated application.
- Standalone notification domain, messaging abstractions and the template packaging project built separately.
- AutoMapper 13.0.1 still produces high-severity NU1903 advisories. Patched versions require a different licensing model (introduced in 15); changing that licensing dependency is a separate release decision. Do not treat successful tests as production security approval.
- Existing nullable/analysis warnings remain. No warning suppression was added for this migration.
- The SDK was verified at the user-local Bonyan/dotnet directory on the development machine. Standard dotnet and IDE discovery require SDK 11 to be visible to those tools.
- Generated plugin DLL/PDB artifacts and user IDE settings are excluded from source commits. They must be regenerated for the new runtime.
