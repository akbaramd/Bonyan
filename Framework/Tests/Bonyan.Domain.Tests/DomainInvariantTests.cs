using System.ComponentModel;
using System.Text.Json;
using Bonyan.Domain.Aggregate;
using Bonyan.Domain.Aggregate.Abstractions;
using Bonyan.Domain.DomainEvent.Abstractions;
using Bonyan.Domain.Entities;
using Bonyan.Domain.Enumerations;
using Bonyan.Domain.Events;
using Bonyan.Domain.Specifications;
using Bonyan.Domain.ValueObjects;

namespace Bonyan.Domain.Tests;

public sealed class DomainInvariantTests
{
    [Fact]
    public void FullAggregateConstructorAssignsIdentityAndCreationTime()
    {
        var before = DateTime.UtcNow;
        var entity = new Audited(7);
        Assert.Equal(7, entity.Id);
        Assert.InRange(entity.CreatedAt, before, DateTime.UtcNow);
        Assert.Null(entity.ModifiedAt);
        Assert.IsAssignableFrom<IBonCreationAggregateRoot>(entity);
        Assert.IsAssignableFrom<IBonModificationAggregateRoot>(entity);
        Assert.IsAssignableFrom<IBonSoftDeleteAggregateRoot>(entity);
        Assert.Throws<ArgumentException>(() => new Audited(0));
        Assert.NotEqual(default, new Audited().CreatedAt);
    }

    [Fact]
    public void SoftDeleteAndRestorePreserveStateAndTimestamp()
    {
        var entity = new Audited(7);
        var original = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        entity.SoftDelete(original);
        entity.SoftDelete(original.AddDays(1));
        Assert.True(entity.IsDeleted);
        Assert.Equal(original, entity.DeletedAt);
        entity.Restore();
        entity.Restore();
        Assert.False(entity.IsDeleted);
        Assert.Null(entity.DeletedAt);
        entity.SoftDelete(original.AddDays(2));
        Assert.Equal(original.AddDays(2), entity.DeletedAt);
        Assert.Throws<ArgumentException>(() => entity.SoftDelete(DateTime.SpecifyKind(original, DateTimeKind.Unspecified)));
    }

    [Fact]
    public void EventAcknowledgementUsesOccurrenceIdentityAndPreservesSnapshot()
    {
        var aggregate = new Audited(7);
        var first = new Changed(1);
        var second = new Changed(1);
        aggregate.Raise(first);
        aggregate.Raise(second);
        var snapshot = aggregate.DomainEvents;
        aggregate.AcknowledgeEvent(second);
        aggregate.Raise(new Changed(2));
        Assert.Equal(2, snapshot.Count);
        Assert.Same(first, aggregate.DomainEvents.First());
        Assert.Equal(new Changed(2), aggregate.DomainEvents.Last());
        aggregate.AcknowledgeEvent(new Changed(1));
        Assert.Equal(2, aggregate.DomainEvents.Count);
    }

    [Fact]
    public void IdGenerationNeverOverwritesAnAssignedIdentity()
    {
        var entity = new Audited(7);
        BonEntityHelper.TrySetId(entity, () => throw new InvalidOperationException("Must not call factory."));
        Assert.Equal(7, entity.Id);
        var transient = new Audited();
        BonEntityHelper.TrySetId(transient, () => 8);
        Assert.Equal(8, transient.Id);
        var disabled = new DisabledEntity();
        BonEntityHelper.TrySetId(disabled, () => throw new InvalidOperationException(), true);
        Assert.Equal(0, disabled.Id);
        Assert.Throws<InvalidOperationException>(() => BonEntityHelper.TrySetId(new Audited(), () => 0));
    }

    [Fact]
    public void EmptyStrongIdentifiersDoNotMakeTransientEntitiesEqual()
    {
        var first = new StrongEntity { Id = new StrongId() };
        var second = new StrongEntity { Id = new StrongId() };
        Assert.Null(first.GetKey());
        Assert.True(BonEntityHelper.HasDefaultId(first));
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void StrongIdentifiersRoundTripThroughScalarConverterAndJson()
    {
        var original = StrongId.NewId();
        var converter = TypeDescriptor.GetConverter(typeof(StrongId));
        Assert.True(converter.CanConvertFrom(typeof(string)));
        Assert.Equal(original, converter.ConvertFromInvariantString(original.Value.ToString()));
        Assert.Equal(original.Value.ToString(), converter.ConvertToInvariantString(original));
        Assert.Equal(original, JsonSerializer.Deserialize<StrongId>(JsonSerializer.Serialize(original)));
        Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString(Guid.Empty.ToString()));
        Assert.False(StrongId.TryParse(Guid.Empty.ToString(), out _));
        Assert.True(StrongId.TryParse(original.Value.ToString(), out var parsed));
        Assert.Equal(original, parsed);
        Assert.Throws<ArgumentException>(() => new StrongId { Value = Guid.Empty });
        Assert.Throws<ArgumentException>(() => TextId.FromValue(" "));
        var textConverter = TypeDescriptor.GetConverter(typeof(TextId));
        Assert.Equal(TextId.FromValue("key"), textConverter.ConvertFromInvariantString("key"));
    }

    [Fact]
    public void FactoryValidatesFinalConfiguredState()
    {
        var factory = new ConfiguringFactory();
        Assert.Equal(5, factory.Create().Id);
        Assert.Equal(new[] { "initialize", "configure", "validate" }, factory.Calls);
        Assert.Throws<InvalidOperationException>(() => new NullFactory().Create());
    }

    [Fact]
    public void PredicateSpecificationsComposeWithoutChangingTheirOperands()
    {
        var above = new BonPredicateSpecification<Audited>(entity => entity.Id > 2);
        var even = new BonPredicateSpecification<Audited>(entity => entity.Id % 2 == 0);
        var combined = above.And(even);
        Assert.True(combined.IsSatisfiedBy(new Audited(4)));
        Assert.False(combined.IsSatisfiedBy(new Audited(3)));
        Assert.True(above.IsSatisfiedBy(new Audited(3)));
        Assert.True(above.Or(even).IsSatisfiedBy(new Audited(2)));
        Assert.True(combined.Not().IsSatisfiedBy(new Audited(3)));
        Assert.DoesNotContain("Invoke", combined.Predicate.ToString());
    }

    [Fact]
    public void EnumerationCannotCompareDifferentEnumerationTypes()
    {
        var first = new State(1, "a");
        Assert.Equal(1, first.CompareTo(null));
        Assert.Throws<ArgumentException>(() => first.CompareTo(new OtherState(1, "a")));
        Assert.Throws<ArgumentException>(() => new State(1, " "));
        Assert.False(BonEnumeration.TryParse<State>("", out _));
        Assert.False(BonEnumeration.TryParse<State>(99, out _));
    }

    [Fact]
    public void EnumerationCatalogValidatesDuplicatesAndResolvesCaseInsensitiveNames()
    {
        Assert.Same(CatalogState.Active, BonEnumeration.FromName<CatalogState>("ACTIVE"));
        Assert.Same(CatalogState.Active, BonEnumeration.FromId<CatalogState>(1));
        Assert.Single(BonEnumeration.GetAll<CatalogState>());
        var exception = Assert.Throws<TypeInitializationException>(() => BonEnumeration.GetAll<DuplicateState>());
        Assert.IsType<InvalidOperationException>(exception.InnerException);
    }

    private sealed class CatalogState(int id, string name) : BonEnumeration(id, name)
    {
        public static readonly CatalogState Active = new(1, "active");
        public static readonly CatalogState Alias = Active;
    }

    private sealed class DuplicateState(int id, string name) : BonEnumeration(id, name)
    {
        public static readonly DuplicateState First = new(1, "first");
        public static readonly DuplicateState Second = new(1, "second");
    }

    [Fact]
    public void EventTimeIsExplicitAndMustBeUtc()
    {
        var instant = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        Assert.Equal(instant, new DatedEvent(instant).DateOccurred);
        Assert.Throws<ArgumentException>(() => new DatedEvent(DateTime.SpecifyKind(instant, DateTimeKind.Unspecified)));
    }

    public sealed class Audited : BonFullAggregateRoot<int>
    {
        public Audited() { }
        public Audited(int id) : base(id) { }
        public void Raise(IBonDomainEvent domainEvent) => AddDomainEvent(domainEvent);
    }

    [DisableIdGeneration]
    private sealed class DisabledEntity : BonEntity<int>;
    private sealed class StrongEntity : BonEntity<StrongId>;
    public sealed class StrongId : BonBusinessId<StrongId>;
    public sealed class TextId : BonBusinessId<TextId, string>;
    private sealed record Changed(int Value) : IBonDomainEvent;
    private sealed class DatedEvent(DateTime instant) : BonDomainEvent(instant);
    private sealed class State(int id, string name) : BonEnumeration(id, name);
    private sealed class OtherState(int id, string name) : BonEnumeration(id, name);

    private sealed class ConfiguringFactory : EntityFactory<Audited>
    {
        public List<string> Calls { get; } = [];
        protected override Audited Initialize() { Calls.Add("initialize"); return new(); }
        protected override void Configure(Audited entity) { Calls.Add("configure"); entity.Id = 5; }
        protected override void Validate(Audited entity) { Calls.Add("validate"); Assert.Equal(5, entity.Id); }
    }

    private sealed class NullFactory : EntityFactory<Audited>
    {
        protected override Audited Initialize() => null!;
    }
}
