namespace Bonyan.Domain.Specification.Abstractions;

/// <summary>Describes a query without executing it or depending on a persistence provider.</summary>
public interface IBonSpecification<T> where T : class
{
    /// <summary>Applies criteria, ordering and navigation loading to the supplied context.</summary>
    void Handle(IBonSpecificationContext<T> context);
}
