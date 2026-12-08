using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.UnitOfWork;

/// <summary>Creates owning scopes and restores the ambient scope on disposal.</summary>
public class BonUnitOfWorkManager(IBonAmbientBonUnitOfWork ambient, IServiceScopeFactory serviceScopeFactory) : IBonUnitOfWorkManager
{
    [Obsolete("This will be removed in next versions.")]
    public static AsyncLocal<bool> DisableObsoleteDbContextCreationWarning { get; } = new();

    public IBonUnitOfWork? Current => ambient.GetCurrentByChecking();

    public IBonUnitOfWork Begin(BonUnitOfWorkOptions options, bool requiresNew = false)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        if (!requiresNew && Current is { } current)
        {
            if (current.IsRollbackOnly)
                throw new InvalidOperationException("The ambient unit of work is rollback-only.");
            current.TimeoutToken.ThrowIfCancellationRequested();
            var ownerOptions = current.Options;
            if (options.IsTransactional && !ownerOptions.IsTransactional ||
                options.IsolationLevel is { } isolation && isolation != ownerOptions.IsolationLevel)
                throw new InvalidOperationException("The requested transaction policy is incompatible with the ambient unit of work. Use requires-new.");
            // The outer owner determines the timeout and transaction characteristics.
            return new BonChildUnitOfWork(current);
        }
        if (!requiresNew && ambient.UnitOfWork is { IsReserved: true } reserved)
        {
            reserved.Initialize(options);
            return new BonChildUnitOfWork(reserved);
        }

        if (!requiresNew && ambient.UnitOfWork is { State: BonUnitOfWorkState.RolledBack or BonUnitOfWorkState.Faulted or BonUnitOfWorkState.Committed or BonUnitOfWorkState.Committing or BonUnitOfWorkState.RollingBack })
            throw new InvalidOperationException("Dispose the terminal ambient unit of work or explicitly open a requires-new operation.");
        return CreateNewUnitOfWork(uow => uow.Initialize(options));
    }

    public IBonUnitOfWork Reserve(string reservationName, bool requiresNew = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reservationName);
        if (!requiresNew && ambient.UnitOfWork is { } current && current.IsReservedFor(reservationName))
            return new BonChildUnitOfWork(current);
        return CreateNewUnitOfWork(uow => uow.Reserve(reservationName));
    }

    public void BeginReserved(string reservationName, BonUnitOfWorkOptions options)
    {
        if (!TryBeginReserved(reservationName, options))
            throw new InvalidOperationException($"No current reservation named '{reservationName}'.");
    }

    public bool TryBeginReserved(string reservationName, BonUnitOfWorkOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reservationName);
        ArgumentNullException.ThrowIfNull(options);
        // Do not initialize a reservation hidden behind a requires-new owner.
        if (ambient.UnitOfWork is not { } current || !current.IsReservedFor(reservationName)) return false;
        current.Initialize(options);
        return true;
    }

    private IBonUnitOfWork CreateNewUnitOfWork(Action<IBonUnitOfWork> initialize)
    {
        var scope = serviceScopeFactory.CreateAsyncScope();
        var outer = ambient.UnitOfWork;
        try
        {
            var uow = scope.ServiceProvider.GetRequiredService<IBonUnitOfWork>();
            uow.SetOuter(outer);
            initialize(uow);
            uow.Disposed += (_, _) =>
            {
                // Out-of-order disposal must not overwrite a newer active scope.
                if (ambient.UnitOfWork is null || ReferenceEquals(ambient.UnitOfWork, outer))
                    ambient.SetUnitOfWork(outer);
                if (uow is not BonUnitOfWork) Nito.AsyncEx.AsyncContext.Run(() => scope.DisposeAsync().AsTask());
            };
            if (uow is BonUnitOfWork owner) owner.OwnScope(scope.DisposeAsync);
            ambient.SetUnitOfWork(uow);
            return uow;
        }
        catch (Exception failure)
        {
            try { Nito.AsyncEx.AsyncContext.Run(() => scope.DisposeAsync().AsTask()); }
            catch (Exception cleanup) { failure.Data["Bonyan.UnitOfWork.ScopeDisposalError"] = cleanup; }
            throw;
        }
    }
}
