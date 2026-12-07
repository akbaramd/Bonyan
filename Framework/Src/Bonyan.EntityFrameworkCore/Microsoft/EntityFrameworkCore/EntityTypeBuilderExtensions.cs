using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using Bonyan.Domain.Aggregate.Abstractions;
using Bonyan.Domain.Audit.Abstractions;
using Bonyan.Domain.Enumerations;
using Bonyan.Domain.ValueObjects;
using Bonyan.EntityFrameworkCore.ValueObjects;
using Bonyan.MultiTenant;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Microsoft.EntityFrameworkCore;

/// <summary>Maps the Bonyan domain conventions to EF Core model metadata.</summary>
public static class EntityTypeBuilderExtensions
{
    public static EntityTypeBuilder ConfigureByConvention(this EntityTypeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var entityType = builder.Metadata.ClrType;

        if (typeof(IBonCreationAuditable).IsAssignableFrom(entityType))
            builder.Property(nameof(IBonCreationAuditable.CreatedAt))
                .IsRequired().HasColumnName(nameof(IBonCreationAuditable.CreatedAt));

        if (typeof(IBonModificationAuditable).IsAssignableFrom(entityType))
            builder.Property(nameof(IBonModificationAuditable.ModifiedAt))
                .IsRequired(false).HasColumnName(nameof(IBonModificationAuditable.ModifiedAt));

        if (typeof(IBonSoftDeleteAuditable).IsAssignableFrom(entityType))
        {
            builder.Property(nameof(IBonSoftDeleteAuditable.IsDeleted))
                .IsRequired().HasDefaultValue(false).HasColumnName(nameof(IBonSoftDeleteAuditable.IsDeleted));
            builder.Property(nameof(IBonSoftDeleteAuditable.DeletedAt))
                .IsRequired(false).HasColumnName(nameof(IBonSoftDeleteAuditable.DeletedAt));
        }

        builder.ConfigureBusinessIdProperties();
        builder.ConfigureEnumerationProperties();
        builder.TryConfigureMultiTenant();

        if (typeof(IBonAggregateRoot).IsAssignableFrom(entityType))
            builder.Ignore(nameof(IBonAggregateRoot.DomainEvents));

        return builder;
    }

    public static void TryConfigureMultiTenant(this EntityTypeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (typeof(IBonMultiTenant).IsAssignableFrom(builder.Metadata.ClrType))
            builder.Property(nameof(IBonMultiTenant.TenantId))
                .IsRequired(false).HasColumnName(nameof(IBonMultiTenant.TenantId));
    }

    /// <summary>Maps enumeration properties to their stable integer identities.</summary>
    public static EntityTypeBuilder ConfigureEnumerationProperties(this EntityTypeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var nullability = new NullabilityInfoContext();

        foreach (var property in GetMappedProperties(builder))
        {
            if (!property.PropertyType.IsSubclassOf(typeof(BonEnumeration)))
                continue;

            var converterType = typeof(EnumerationValueConverter<>).MakeGenericType(property.PropertyType);
            var converter = (ValueConverter)Activator.CreateInstance(converterType)!;
            builder.Property(property.PropertyType, property.Name)
                .HasConversion(converter)
                .HasColumnName($"{property.Name}Id")
                .IsRequired(nullability.Create(property).ReadState != NullabilityState.Nullable);
        }

        return builder;
    }

    /// <summary>Maps strongly typed identifiers to the underlying scalar without swallowing configuration failures.</summary>
    public static EntityTypeBuilder ConfigureBusinessIdProperties(this EntityTypeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        foreach (var property in GetMappedProperties(builder))
        {
            var keyType = FindBusinessIdKeyType(property.PropertyType);
            if (keyType is null)
                continue;

            var converterType = typeof(BonBusinessIdConverter<,>).MakeGenericType(property.PropertyType, keyType);
            var converter = (ValueConverter)Activator.CreateInstance(converterType)!;
            builder.Property(property.PropertyType, property.Name)
                .HasConversion(converter)
                .HasColumnName(property.Name);
        }

        return builder;
    }

    private static IEnumerable<PropertyInfo> GetMappedProperties(EntityTypeBuilder builder)
        => builder.Metadata.ClrType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.GetIndexParameters().Length == 0 &&
                               property.GetMethod is not null &&
                               !property.IsDefined(typeof(NotMappedAttribute), inherit: true));

    private static Type? FindBusinessIdKeyType(Type? type)
    {
        for (; type is not null; type = type.BaseType)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(BonBusinessId<,>))
                return type.GetGenericArguments()[1];
        }

        return null;
    }
}

/// <summary>Converts enumeration values without silently substituting an unknown database identity.</summary>
public class EnumerationValueConverter<TEnumeration> : ValueConverter<TEnumeration, int>
    where TEnumeration : BonEnumeration
{
    public EnumerationValueConverter() : base(
        value => value.Id,
        id => BonEnumeration.GetByIdOrThrow<TEnumeration>(id))
    {
    }
}
