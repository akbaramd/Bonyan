using Bonyan.Domain.Specification.Abstractions;

namespace Bonyan.Domain.Specifications;

/// <summary>Base for domain query specifications. Describe queries without executing them.</summary>
public abstract class BonSpecification<T> : IBonSpecification<T> where T : class
{
    /// <inheritdoc />
    public abstract void Handle(IBonSpecificationContext<T> context);
}
