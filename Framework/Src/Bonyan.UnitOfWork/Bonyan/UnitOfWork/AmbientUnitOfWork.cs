namespace Bonyan.UnitOfWork;

/// <summary>Tracks the owning scope in the current async execution flow.</summary>
public class BonAmbientBonUnitOfWork : IBonAmbientBonUnitOfWork
{
    private readonly AsyncLocal<IBonUnitOfWork?> _current = new();

    public IBonUnitOfWork? UnitOfWork
    {
        get
        {
            var current = _current.Value;
            while (current?.IsDisposed == true) current = current.Outer;
            return current;
        }
    }

    public void SetUnitOfWork(IBonUnitOfWork? unitOfWork) => _current.Value = unitOfWork;

    // A reserved or terminal inner scope masks the outer scope until it is disposed.
    // Never redirect a failed operation to an unrelated outer transaction.
    public IBonUnitOfWork? GetCurrentByChecking() =>
        UnitOfWork is { State: BonUnitOfWorkState.Active or BonUnitOfWorkState.Completing } current
            ? current
            : null;
}
