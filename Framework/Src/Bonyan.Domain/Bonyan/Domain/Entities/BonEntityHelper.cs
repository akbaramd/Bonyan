using System.Linq.Expressions;
using System.Reflection;
using Bonyan.Core;
using Bonyan.Exceptions;
using Bonyan.Helpers;
using Bonyan.Domain.Entity;
using Bonyan.Domain.ValueObjects;
using Bonyan.MultiTenant;
using JetBrains.Annotations;

namespace Bonyan.Domain.Entities;

/// <summary>
///     Helper methods for entities.
/// </summary>
public static class BonEntityHelper
{
    /// <summary>
    /// Checks if the entity implements multi-tenancy.
    /// </summary>
    public static bool IsMultiTenant<TEntity>()
        where TEntity : IBonEntity
    {
        return IsMultiTenant(typeof(TEntity));
    }

    public static bool IsMultiTenant(Type type)
    {
        return typeof(IBonMultiTenant).IsAssignableFrom(type);
    }

    /// <summary>
    /// Checks if two entities are equal.
    /// </summary>
    public static bool EntityEquals(IBonEntity? entity1, IBonEntity? entity2)
    {
        if (entity1 == null || entity2 == null) return false;

        // Same instances must be considered as equal
        if (ReferenceEquals(entity1, entity2)) return true;

        // Exact types preserve symmetry and transitivity of identity.
        if (entity1.GetType() != entity2.GetType())
            return false;

        if ((entity1 as IBonMultiTenant)?.TenantId != (entity2 as IBonMultiTenant)?.TenantId)
            return false;

        if (HasDefaultKey(entity1) || HasDefaultKey(entity2))
            return false;

        return Equals(entity1.GetKey(), entity2.GetKey());
    }

    public static bool IsEntity([NotNull] Type type)
    {
        Check.NotNull(type, nameof(type));
        return typeof(IBonEntity).IsAssignableFrom(type);
    }

    public static bool IsValueObject([NotNull] Type type)
    {
        Check.NotNull(type, nameof(type));
        return typeof(BonValueObject).IsAssignableFrom(type);
    }

    public static bool IsValueObject(object? obj)
    {
        return obj != null && IsValueObject(obj.GetType());
    }

    public static void CheckEntity([NotNull] Type type)
    {
        Check.NotNull(type, nameof(type));
        if (!IsEntity(type))
            throw new BonException(
                $"Given {nameof(type)} is not an entity: {type.AssemblyQualifiedName}. It must implement {typeof(IBonEntity).AssemblyQualifiedName}.");
    }

    public static bool IsEntityWithId([NotNull] Type type)
    {
        foreach (var interfaceType in type.GetInterfaces())
            if (interfaceType.GetTypeInfo().IsGenericType &&
                interfaceType.GetGenericTypeDefinition() == typeof(IBonEntity<>))
                return true;

        return false;
    }

    public static bool HasDefaultId<TKey>(IBonEntity<TKey> bonEntity)
    {
        ArgumentNullException.ThrowIfNull(bonEntity);
        return IsDefaultKeyValue(bonEntity.Id);
    }

    private static bool IsDefaultKeyValue(object? value) => value switch
    {
        null => true,
        IBonBusinessId { IsAssigned: false } => true,
        string text => string.IsNullOrWhiteSpace(text),
        // Nonpositive integral keys remain reserved for unassigned/temporary identities.
        int number => number <= 0,
        long number => number <= 0,
        _ => TypeHelper.IsDefaultValue(value)
    };

    public static bool HasDefaultKey([NotNull] IBonEntity bonEntity)
    {
        Check.NotNull(bonEntity, nameof(bonEntity));
        var key = bonEntity.GetKey();
        return IsDefaultKeyValue(key);
    }

    /// <summary>
    /// Tries to find the primary key type of the given entity type.
    /// </summary>
    public static Type? FindPrimaryKeyType<TEntity>()
        where TEntity : IBonEntity
    {
        return FindPrimaryKeyType(typeof(TEntity));
    }

    /// <summary>
    /// Tries to find the primary key type of the given entity type.
    /// </summary>
    public static Type? FindPrimaryKeyType([NotNull] Type entityType)
    {
        Check.NotNull(entityType, nameof(entityType));
        if (!typeof(IBonEntity).IsAssignableFrom(entityType))
            throw new BonException(
                $"Given {nameof(entityType)} is not an entity. It should implement {typeof(IBonEntity).AssemblyQualifiedName}!");

        foreach (var interfaceType in entityType.GetTypeInfo().GetInterfaces())
            if (interfaceType.GetTypeInfo().IsGenericType &&
                interfaceType.GetGenericTypeDefinition() == typeof(IBonEntity<>))
                return interfaceType.GenericTypeArguments[0];

        return null;
    }

    public static Expression<Func<TEntity, bool>> CreateEqualityExpressionForId<TEntity, TKey>(TKey id)
        where TEntity : IBonEntity<TKey>
    {
        // Capture the typed key directly; Convert.ChangeType is not valid for
        // arbitrary value-object identifiers.
        return entity => entity.Id != null && entity.Id.Equals(id);
    }

    public static void TrySetId<TKey>(
        IBonEntity<TKey> bonEntity,
        Func<TKey> idFactory,
        bool checkForDisableIdGenerationAttribute = false)
    {
        ArgumentNullException.ThrowIfNull(bonEntity);
        ArgumentNullException.ThrowIfNull(idFactory);
        if (!HasDefaultId(bonEntity))
            return;

        if (checkForDisableIdGenerationAttribute &&
            (bonEntity.GetType().IsDefined(typeof(DisableIdGenerationAttribute), inherit: true) ||
             bonEntity.GetType().GetProperty(nameof(IBonEntity<TKey>.Id))?
                 .IsDefined(typeof(DisableIdGenerationAttribute), inherit: true) == true))
            return;

        var id = idFactory();
        if (IsDefaultKeyValue(id))
            throw new InvalidOperationException("The identity factory returned an unassigned identifier.");

        bonEntity.Id = id;
    }

    public static void TrySetTenantId(IBonEntity bonEntity)
    {
        TrySetTenantId(bonEntity, AsyncLocalCurrentTenantAccessor.Instance.Current?.TenantId);
    }

    /// <summary>Assigns the tenant explicitly, including the host tenant (null).</summary>
    public static void TrySetTenantId(IBonEntity bonEntity, Guid? tenantId)
    {
        ArgumentNullException.ThrowIfNull(bonEntity);
        if (bonEntity is IBonMultiTenant multiTenantEntity && tenantId != multiTenantEntity.TenantId)
            multiTenantEntity.TenantId = tenantId;
    }
}
