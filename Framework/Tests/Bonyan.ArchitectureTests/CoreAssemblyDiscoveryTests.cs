using Bonyan.Modularity.Abstractions;
using Xunit;

namespace Bonyan.ArchitectureTests;

public sealed class CoreAssemblyDiscoveryTests
{
    [Fact]
    public void ArchitectureScanIncludesTheCoreAssemblyAndEnforcesItsBoundary()
    {
        var assemblies = AssemblyDiscovery.LoadBonyanAssemblies();
        var core = Assert.Single(assemblies.Where(x => x.GetName().Name == typeof(BonModule).Assembly.GetName().Name));
        Assert.DoesNotContain(core.GetReferencedAssemblies(), reference =>
            reference.Name!.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) ||
            reference.Name.StartsWith("Bonyan.AspNetCore", StringComparison.Ordinal));
    }
}
