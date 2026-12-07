using Bonyan.Domain.Specification.Abstractions;

namespace Bonyan.Domain.Specifications;

public abstract class BonSpecification<T> : IBonSpecification<T> where T : class
{
  // The Handle method will be implemented by derived classes
  public abstract void Handle(IBonSpecificationContext<T> context);
}