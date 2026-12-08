namespace Bonyan.UnitOfWork;

/// <summary>
/// A participation handle, not a savepoint. Failure or abandonment prevents the
/// owning transaction from committing. Only the owner commits or disposes resources.
/// </summary>
internal sealed class BonChildUnitOfWork : IBonUnitOfWork
{
    private readonly IBonUnitOfWork parent;
    private int _joined;

    public BonChildUnitOfWork(IBonUnitOfWork owner)
    {
        parent = owner ?? throw new ArgumentNullException(nameof(owner));
        if (parent is BonUnitOfWork root && !root.IsReserved) { root.Join(); _joined = 1; }
    }
    private int _completed;
    private int _disposed;
    public Guid Id => parent.Id;
    public IBonUnitOfWorkOptions Options => parent.Options;
    public IBonUnitOfWork? Outer => parent.Outer;
    public bool IsReserved => parent.IsReserved;
    public bool IsDisposed => Volatile.Read(ref _disposed) != 0 || parent.IsDisposed;
    public bool IsCompleted => Volatile.Read(ref _completed) != 0 || parent.IsCompleted;
    public BonUnitOfWorkState State => parent.State;
    public bool IsRollbackOnly => parent.IsRollbackOnly;
    public IReadOnlyList<Exception> CleanupErrors => parent.CleanupErrors;
    public CancellationToken TimeoutToken => parent.TimeoutToken;
    public string? ReservationName => parent.ReservationName;
    public IServiceProvider ServiceProvider => parent.ServiceProvider;
    public Dictionary<string, object> Items => parent.Items;

    public event EventHandler<UnitOfWorkFailedEventArgs> Failed
    {
        add => parent.Failed += value;
        remove => parent.Failed -= value;
    }

    public event EventHandler<UnitOfWorkEventArgs> Disposed
    {
        add => parent.Disposed += value;
        remove => parent.Disposed -= value;
    }

    public void SetOuter(IBonUnitOfWork? outer) => throw new InvalidOperationException("A child cannot change its owner.");
    public void Initialize(BonUnitOfWorkOptions options) => throw new InvalidOperationException("A child cannot initialize its owner.");
    public void Reserve(string reservationName) => throw new InvalidOperationException("A child cannot reserve its owner.");

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        EnsureOpen();
        return parent.SaveChangesAsync(cancellationToken);
    }

    public Task CompleteAsync(CancellationToken cancellationToken = default)
    {
        EnsureOpen();
        cancellationToken.ThrowIfCancellationRequested();
        TimeoutToken.ThrowIfCancellationRequested();
        if (parent.IsRollbackOnly)
            throw new InvalidOperationException("The owning unit of work is rollback-only.");
        Interlocked.Exchange(ref _completed, 1);
        Leave();
        return Task.CompletedTask;
    }

    public Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        MarkRollbackOnly();
        return Task.CompletedTask;
    }

    public void MarkRollbackOnly(Exception? cause = null) => parent.MarkRollbackOnly(cause);
    public void OnCompleted(Func<Task> handler) { EnsureOpen(); parent.OnCompleted(handler); }

    public void AddOrReplaceLocalEvent(UnitOfWorkEventRecord eventRecord, Predicate<UnitOfWorkEventRecord>? replacementSelector = null)
    { EnsureOpen(); parent.AddOrReplaceLocalEvent(eventRecord, replacementSelector); }

    public void AddOrReplaceDistributedEvent(UnitOfWorkEventRecord eventRecord, Predicate<UnitOfWorkEventRecord>? replacementSelector = null)
    { EnsureOpen(); parent.AddOrReplaceDistributedEvent(eventRecord, replacementSelector); }

    public IBonDatabaseApi? FindDatabaseApi(string key) { EnsureOpen(); return parent.FindDatabaseApi(key); }
    public void AddDatabaseApi(string key, IBonDatabaseApi api) { EnsureOpen(); parent.AddDatabaseApi(key, api); }
    public IBonDatabaseApi GetOrAddDatabaseApi(string key, Func<IBonDatabaseApi> factory)
    { EnsureOpen(); return parent.GetOrAddDatabaseApi(key, factory); }
    public Task<IBonDatabaseApi> GetOrAddDatabaseApiAsync(string key, Func<CancellationToken, Task<IBonDatabaseApi>> factory,
        CancellationToken cancellationToken = default)
    { EnsureOpen(); return parent.GetOrAddDatabaseApiAsync(key, factory, cancellationToken); }

    public IBonTransactionApi? FindTransactionApi(string key) { EnsureOpen(); return parent.FindTransactionApi(key); }
    public void AddTransactionApi(string key, IBonTransactionApi api) { EnsureOpen(); parent.AddTransactionApi(key, api); }
    public IBonTransactionApi GetOrAddTransactionApi(string key, Func<IBonTransactionApi> factory)
    { EnsureOpen(); return parent.GetOrAddTransactionApi(key, factory); }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try { if (!IsCompleted && !parent.IsDisposed) parent.MarkRollbackOnly(); }
        finally { Leave(); }
    }

    public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }

    private void Leave()
    {
        if (Interlocked.Exchange(ref _joined, 0) != 0 && parent is BonUnitOfWork root) root.Leave();
    }

    private void EnsureOpen()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        if (IsCompleted) throw new InvalidOperationException("This participation handle has completed.");
    }
}
