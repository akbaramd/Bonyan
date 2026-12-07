using Bonyan.Domain.Entity;

namespace Bonyan.Domain.Entities;

/// <summary>Creates a fully configured entity and validates its final state before returning it.</summary>
/// <typeparam name="TEntity">The entity type produced by the factory.</typeparam>
public abstract class EntityFactory<TEntity> where TEntity : class, IBonEntity
{
    /// <summary>Creates the initial entity instance.</summary>
    protected abstract TEntity Initialize();

    /// <summary>Applies configuration needed to establish the entity's invariants.</summary>
    protected virtual void Configure(TEntity entity) { }

    /// <summary>Validates the final configured state. Throw if an invariant is violated.</summary>
    protected virtual void Validate(TEntity entity) { }

    /// <summary>Creates, configures and validates a new entity.</summary>
    public TEntity Create()
    {
        var entity = Initialize() ?? throw new InvalidOperationException("The entity factory returned null.");
        Configure(entity);
        Validate(entity);
        return entity;
    }
}
