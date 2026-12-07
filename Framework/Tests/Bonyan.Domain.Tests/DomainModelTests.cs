using Bonyan.Domain.Aggregate;
using Bonyan.Domain.DomainEvent.Abstractions;
using Bonyan.Domain.Entities;
using Bonyan.Domain.Enumerations;
using Bonyan.Domain.ValueObjects;
using Bonyan.MultiTenant;

namespace Bonyan.Domain.Tests;

public sealed class DomainModelTests
{
    [Fact]
    public void DomainDoesNotReferencePersistenceOrEventTransport()
    {
        Assert.DoesNotContain(typeof(BonEntity).Assembly.GetReferencedAssemblies(), reference =>
            reference.Name!.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ||
            reference.Name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) ||
            reference.Name is "Bonyan.Mediator" or "Bonyan.Domain.Mediator" or "Bonyan.Application" or "Bonyan.Validation");
    }

    [Fact]
    public void EntityIdentityIncludesTypeTenantAndNonDefaultKey()
    {
        var tenant = Guid.NewGuid();
        var first = new TenantEntity { Id = 7, TenantId = tenant };
        var equivalent = new TenantEntity { Id = 7, TenantId = tenant };
        var otherTenant = new TenantEntity { Id = 7, TenantId = Guid.NewGuid() };
        Assert.Equal(first, equivalent);
        Assert.Equal(first.GetHashCode(), equivalent.GetHashCode());
        Assert.True(BonEntityHelper.EntityEquals(first, equivalent));
        Assert.NotEqual(first, otherTenant);
        Assert.False(BonEntityHelper.EntityEquals(first, otherTenant));
        Assert.False(BonEntityHelper.EntityEquals(first, new OtherEntity { Id = 7 }));
        var transient = new TenantEntity();
        Assert.Equal(transient, transient);
        Assert.NotEqual(transient, new TenantEntity());
    }

    [Fact]
    public void EnumerationEqualityAgreesAcrossBaseTypeAndObject()
    {
        var first = new State(1, "first");
        var renamed = new State(1, "renamed");
        Assert.True(first == renamed);
        Assert.True(((BonValueObject)first).Equals(renamed));
        Assert.Equal(first.GetHashCode(), renamed.GetHashCode());
        Assert.Equal(State.Active, Assert.Single(BonEnumeration.GetAll<State>()));
    }

    [Fact]
    public void StrongIdentifiersRejectDefaultAndCompareByValue()
    {
        var value = Guid.NewGuid();
        var first = EntityId.FromValue(value);
        var second = EntityId.FromValue(value);
        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.Throws<ArgumentException>(() => EntityId.FromValue(Guid.Empty));
        Assert.Throws<ArgumentException>(() => EntityId.FromString(Guid.Empty.ToString()));
        Assert.Equal(first, EntityId.FromString(value.ToString()));
    }

    [Fact]
    public void BothAggregateFormsAcceptInterfaceEventsAndRejectNull()
    {
        var @event = new Changed(4);
        var keyed = new Aggregate();
        var unkeyed = new UnkeyedAggregate();
        keyed.Raise(@event);
        unkeyed.Raise(@event);
        Assert.Same(@event, Assert.Single(keyed.DomainEvents));
        Assert.Same(@event, Assert.Single(unkeyed.DomainEvents));
        Assert.Throws<ArgumentNullException>(() => keyed.Raise(null!));
        Assert.Throws<ArgumentNullException>(() => unkeyed.Raise(null!));
        keyed.ClearEvents();
        unkeyed.ClearEvents();
        Assert.Empty(keyed.DomainEvents);
        Assert.Empty(unkeyed.DomainEvents);
    }

    private sealed class TenantEntity : BonEntity<int>, IBonMultiTenant
    {
        public Guid? TenantId { get; set; }
    }

    private sealed class OtherEntity : BonEntity<int>;
    public sealed class EntityId : BonBusinessId<EntityId>;
    public sealed class State(int id, string name) : BonEnumeration(id, name)
    {
        public static readonly State Active = new(1, "active");
        public static readonly string UnrelatedField = "not an enumeration";
    }

    private sealed record Changed(int Value) : IBonDomainEvent;
    private sealed class Aggregate : BonAggregateRoot<int>
    {
        public void Raise(IBonDomainEvent @event) => AddDomainEvent(@event);
    }

    private sealed class UnkeyedAggregate : BonAggregateRoot
    {
        public override object GetKey() => 1;
        public void Raise(IBonDomainEvent @event) => AddDomainEvent(@event);
    }
}
