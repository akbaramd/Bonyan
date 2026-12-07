using System.Linq.Expressions;
using System.Reflection;
using Bonyan.DependencyInjection;
using Bonyan.DependencyInjection.ServiceProvider;
using Bonyan.EntityFrameworkCore.Abstractions;
using Bonyan.Domain.Aggregate.Abstractions;
using Bonyan.Domain.Audit.Abstractions;
using Bonyan.Domain.DomainEvent.Abstractions;
using Bonyan.Domain.Entity;
using Bonyan.MultiTenant;
using Bonyan.UnitOfWork;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bonyan.EntityFrameworkCore;

public class BonDbContext<TDbContext> : DbContext, IBonDbContext<TDbContext> where TDbContext : DbContext
{
    public IBonLazyServiceProvider? ServiceProvider { get; set; } = default!;

    public BonDbContext(DbContextOptions<TDbContext> options) : base(options)
    {
    }

    public IBonCurrentTenant? CurrentTenant => ServiceProvider?.GetService<IBonCurrentTenant>();

    private IOptions<BonMultiTenancyOptions>? TenancyOptions =>
        ServiceProvider?.GetService<IOptions<BonMultiTenancyOptions>>();

    private IBonDomainEventDispatcher? DomainEventDispatcher =>
        ServiceProvider?.GetService<IBonDomainEventDispatcher>();

    private IBonAmbientBonUnitOfWork? AmbientUnitOfWork =>
        ServiceProvider?.GetService<IBonAmbientBonUnitOfWork>();

    protected virtual Guid? CurrentTenantId => CurrentTenant?.Id;

    private static readonly MethodInfo ConfigureBasePropertiesMethodInfo
        = typeof(BonDbContext<TDbContext>)
            .GetMethod(
                nameof(ConfigureBaseProperties),
                BindingFlags.Instance | BindingFlags.NonPublic
            )!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            ConfigureBasePropertiesMethodInfo
                .MakeGenericMethod(entityType.ClrType)
                .Invoke(this, new object[] { modelBuilder, entityType });
        }
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => SaveChangesAsync(true, cancellationToken);

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        var unitOfWork = AmbientUnitOfWork?.UnitOfWork;
        EnsureSaveAllowed(unitOfWork);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, unitOfWork?.TimeoutToken ?? CancellationToken.None);
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            var events = PrepareSave();
            var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, linked.Token);
            await DispatchEventsAsync(events, linked.Token);
            return result;
        }
        catch (Exception failure)
        {
            unitOfWork?.MarkRollbackOnly(failure);
            throw;
        }
    }

    public override int SaveChanges() => SaveChanges(true);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var unitOfWork = AmbientUnitOfWork?.UnitOfWork;
        EnsureSaveAllowed(unitOfWork);
        try
        {
            unitOfWork?.TimeoutToken.ThrowIfCancellationRequested();
            var events = PrepareSave();
            var result = base.SaveChanges(acceptAllChangesOnSuccess);
            Nito.AsyncEx.AsyncContext.Run(() => DispatchEventsAsync(events, unitOfWork?.TimeoutToken ?? CancellationToken.None));
            return result;
        }
        catch (Exception failure)
        {
            unitOfWork?.MarkRollbackOnly(failure);
            throw;
        }
    }

    private void EnsureSaveAllowed(IBonUnitOfWork? unitOfWork)
    {
        if (unitOfWork is not null &&
            (unitOfWork.IsRollbackOnly ||
             unitOfWork.State is not (BonUnitOfWorkState.Active or BonUnitOfWorkState.Completing)))
            throw new InvalidOperationException("The ambient unit of work cannot accept database writes.");
        if (unitOfWork is not null && CurrentTenant is { } tenant)
            EfCoreUnitOfWorkTenantGuard.BindOrValidate(unitOfWork, tenant.Id);
    }

    private IReadOnlyList<PendingEvents> PrepareSave()
    {
        var entries = ChangeTracker.Entries().ToArray();
        var now = DateTime.UtcNow;
        foreach (var entry in entries)
        {
            if (entry.State == EntityState.Added && entry.Entity is IBonCreationAuditable { CreatedAt: var createdAt } creation &&
                createdAt == default)
                creation.CreatedAt = now;

            if (entry.State != EntityState.Modified)
                continue;

            if (entry.Entity is IBonModificationAuditable modification)
                modification.ModifiedAt = now;

            if (entry.Entity is IBonSoftDeleteAuditable deletion)
            {
                if (deletion.IsDeleted)
                    deletion.DeletedAt ??= now;
                else
                    deletion.DeletedAt = null;
            }
        }

        return entries.Select(entry => entry.Entity)
            .OfType<IBonAggregateRoot>()
            .Select(aggregate => new PendingEvents(aggregate, aggregate.DomainEvents.ToArray()))
            .Where(pending => pending.Events.Length > 0)
            .ToArray();
    }

    private async Task DispatchEventsAsync(IReadOnlyList<PendingEvents> pendingEvents, CancellationToken cancellationToken)
    {
        var unitOfWork = AmbientUnitOfWork?.GetCurrentByChecking();
        var dispatcher = unitOfWork is null ? DomainEventDispatcher : null;
        if (unitOfWork is null && dispatcher is null)
            return;

        foreach (var pending in pendingEvents)
        {
            foreach (var domainEvent in pending.Events)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (unitOfWork is not null)
                    unitOfWork.EnqueueLocalEvent(domainEvent);
                else
                    await dispatcher!.DispatchAsync(domainEvent, cancellationToken);

                // Do not discard other events raised by a handler, or events whose dispatch failed.
                pending.Aggregate.AcknowledgeEvent(domainEvent);
            }
        }
    }

    private sealed record PendingEvents(IBonAggregateRoot Aggregate, IBonDomainEvent[] Events);

    public Task<int> SaveChangesOnDbContextAsync(bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected virtual void ConfigureBaseProperties<TEntity>(ModelBuilder modelBuilder,
        IMutableEntityType mutableEntityType)
        where TEntity : class
    {
        if (mutableEntityType.IsOwned())
        {
            return;
        }

        if (!typeof(IBonEntity).IsAssignableFrom(typeof(TEntity)))
        {
            return;
        }

        modelBuilder.Entity<TEntity>().ConfigureByConvention();

        ConfigureGlobalFilters<TEntity>(modelBuilder, mutableEntityType);
    }

    protected virtual void ConfigureGlobalFilters<TEntity>(ModelBuilder modelBuilder,
        IMutableEntityType mutableEntityType)
        where TEntity : class
    {
        if (mutableEntityType.BaseType == null && ShouldFilterEntity<TEntity>(mutableEntityType))
        {
            var filterExpression = CreateFilterExpression<TEntity>();
            if (filterExpression != null)
            {
                modelBuilder.Entity<TEntity>().HasBonyanQueryFilter(filterExpression);
            }
        }
    }

    protected virtual bool ShouldFilterEntity<TEntity>(IMutableEntityType entityType) where TEntity : class
    {
        if (typeof(IBonMultiTenant).IsAssignableFrom(typeof(TEntity)))
        {
            return true;
        }

        if (typeof(IBonSoftDeleteAuditable).IsAssignableFrom(typeof(TEntity)))
        {
            return true;
        }

        return false;
    }

    protected virtual Expression<Func<TEntity, bool>>? CreateFilterExpression<TEntity>()
        where TEntity : class
    {
        Expression<Func<TEntity, bool>>? expression = null;

        if (typeof(IBonSoftDeleteAuditable).IsAssignableFrom(typeof(TEntity)))
        {
            expression = e => !EF.Property<bool>(e, "IsDeleted");
        }

        if (TenancyOptions != null && TenancyOptions is { Value.IsEnabled: true } &&
            typeof(IBonMultiTenant).IsAssignableFrom(typeof(TEntity)))
        {
            Expression<Func<TEntity, bool>>
                multiTenantFilter = e => EF.Property<Guid>(e, "TenantId") == CurrentTenantId;
            expression = expression == null
                ? multiTenantFilter
                : BonQueryFilterExpressionHelper.CombineExpressions(expression, multiTenantFilter);
        }

        return expression;
    }
}
