using Bonyan.Domain.Entity;
using Bonyan.Domain.Repository.Abstractions;
using Bonyan.Domain.Specification.Abstractions;

namespace Bonyan.Domain.Abstractions.Tests;

public sealed class BoundaryTests
{
    [Fact]
    public void ContractsReferenceOnlyCoreAndSystemAssemblies()
    {
        Assert.DoesNotContain(typeof(IBonEntity).Assembly.GetReferencedAssemblies(), reference =>
            reference.Name!.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ||
            reference.Name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) ||
            reference.Name.StartsWith("Bonyan.", StringComparison.Ordinal));
    }

    [Fact]
    public void RepositoryAndIncludeContractsDoNotExposeProviderState()
    {
        Assert.Empty(typeof(IBonRepository).GetProperties());
        var query = typeof(IBonSpecificationContext<>).GetProperty("Query")!;
        Assert.Equal(typeof(IQueryable<>), query.PropertyType.GetGenericTypeDefinition());
        Assert.Empty(typeof(IBonIncludeSpecificationContext<,>).GetProperties());
    }
}
