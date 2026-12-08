using Bonyan.Exceptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bonyan.UnitOfWork;

/// <summary>
/// Owns one persistence scope and its transaction boundary. A unit of work is a sequential
/// logical operation, not a thread-safe DbContext execution environment.
/// </summary>
public class BonUnitOfWork : IBonUnitOfWork
{
    public static bool EnableObsoleteDbContextCreationWarning { get; } = false;
    public const string UnitOfWorkReservationName = "_BonyanActionUnitOfWork";

    private readonly object _gate = new();
    private readonly SemaphoreSlim _databaseCreation = new(1, 1);
    private readonly Dictionary<string, IBonDatabaseApi> _databaseApis = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IBonTransactionApi> _transactionApis = new(StringComparer.Ordinal);
    private readonly HashSet<IBonTransactionApi> _committedTransactions = new(ReferenceEqualityComparer.Instance);
    private readonly BonUnitOfWorkDefaultOptions _defaultOptions;
    private readonly ILogger<BonUnitOfWork>? _logger;
    private BonUnitOfWorkOptions? _options;
    private CancellationTokenSource? _deadline;
    private CancellationToken _timeoutToken;
    private Exception? _exception;
    private int _state;
    private int _disposed;
    private int _rollbackOnly;
    private int _saving;
    private int _creating;
    private bool _rollbackAttempted;
    private Func<ValueTask>? _disposeScope;
    private int _participants;
    private int _maxEventDispatchCycles;
    private int _postCommitInProgress;
    private readonly List<Exception> _cleanupErrors = [];
    private readonly AsyncLocal<bool> _insideFactory = new();
    private readonly AsyncLocal<bool> _completionFlow = new();

    public Guid Id { get; } = Guid.NewGuid();
    public BonUnitOfWorkState State => (BonUnitOfWorkState)Volatile.Read(ref _state);
    public IBonUnitOfWorkOptions Options => _options?.Clone() ?? throw new InvalidOperationException("The unit of work is not initialized.");
    public IBonUnitOfWork? Outer { get; private set; }
    public bool IsReserved => State == BonUnitOfWorkState.Reserved;
    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;
    public bool IsCompleted => State == BonUnitOfWorkState.Committed;
    public bool IsRollbackOnly => Volatile.Read(ref _rollbackOnly) != 0;
    public IReadOnlyList<Exception> CleanupErrors { get { lock (_gate) return Array.AsReadOnly(_cleanupErrors.ToArray()); } }
    public CancellationToken TimeoutToken => _timeoutToken;
    public string? ReservationName { get; private set; }
    public IServiceProvider ServiceProvider { get; }
    public Dictionary<string, object> Items { get; } = new(StringComparer.Ordinal);

    protected List<Func<Task>> CompletedHandlers { get; } = [];
    protected List<UnitOfWorkEventRecord> DistributedEvents { get; } = [];
    protected List<UnitOfWorkEventRecord> LocalEvents { get; } = [];
    protected IUnitOfWorkEventPublisher UnitOfWorkEventPublisher { get; }

    public event EventHandler<UnitOfWorkFailedEventArgs>? Failed;
    public event EventHandler<UnitOfWorkEventArgs>? Disposed;

    public BonUnitOfWork(IServiceProvider serviceProvider, IUnitOfWorkEventPublisher unitOfWorkEventPublisher,
        IOptions<BonUnitOfWorkDefaultOptions> options)
    {
        ServiceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        UnitOfWorkEventPublisher = unitOfWorkEventPublisher ?? throw new ArgumentNullException(nameof(unitOfWorkEventPublisher));
        _defaultOptions = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = serviceProvider.GetService<ILogger<BonUnitOfWork>>();
    }

    internal void OwnScope(Func<ValueTask> disposeScope) => _disposeScope = disposeScope;

    internal void Join()
    {
        lock (_gate) { EnsureUsable(); _participants++; }
    }

    internal void Leave() { lock (_gate) { _participants--; } }

    public virtual void Initialize(BonUnitOfWorkOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        lock (_gate)
        {
            EnsureNotDisposed();
            if (State is not (BonUnitOfWorkState.Created or BonUnitOfWorkState.Reserved))
                throw new InvalidOperationException("The unit of work has already been initialized.");

            _options = _defaultOptions.Normalize(options.Clone());
            _maxEventDispatchCycles = _defaultOptions.MaxEventDispatchCycles;
            if (_options.Timeout is { } milliseconds)
            {
                _deadline = new CancellationTokenSource(milliseconds);
                _timeoutToken = _deadline.Token;
            }
            SetState(BonUnitOfWorkState.Active);
        }
    }

    public virtual void Reserve(string reservationName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reservationName);
        lock (_gate)
        {
            EnsureNotDisposed();
            if (State != BonUnitOfWorkState.Created)
                throw new InvalidOperationException("Only a new unit of work can be reserved.");
            ReservationName = reservationName;
            SetState(BonUnitOfWorkState.Reserved);
        }
    }

    public virtual void SetOuter(IBonUnitOfWork? outer)
    {
        EnsureNotDisposed();
        if (State != BonUnitOfWorkState.Created || ReferenceEquals(this, outer))
            throw new InvalidOperationException("The outer unit of work can only be assigned before initialization.");
        Outer = outer;
    }

    public void MarkRollbackOnly(Exception? cause = null)
    {
        lock (_gate)
        {
            EnsureNotDisposed();
            if (State is BonUnitOfWorkState.Committed or BonUnitOfWorkState.RolledBack or BonUnitOfWorkState.Faulted)
                return;
            if (State == BonUnitOfWorkState.Committing)
                throw new InvalidOperationException("The commit boundary has already been crossed.");
            _exception ??= cause;
            Volatile.Write(ref _rollbackOnly, 1);
        }
    }

    public virtual async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            EnsureUsable();
            if (_saving != 0 || _creating != 0) throw new InvalidOperationException("Concurrent or recursive resource operations are not supported.");
            Volatile.Write(ref _saving, 1);
        }
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, TimeoutToken);
            var token = linked.Token;
            token.ThrowIfCancellationRequested();
            foreach (var api in GetAllActiveDatabaseApis().OfType<ISupportsSavingChanges>())
            {
                token.ThrowIfCancellationRequested();
                await api.SaveChangesAsync(token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            EnsureUsable();
        }
        catch (Exception failure)
        {
            MarkRollbackOnly(failure);
            throw;
        }
        finally
        {
            Volatile.Write(ref _saving, 0);
        }
    }

    public virtual IReadOnlyList<IBonDatabaseApi> GetAllActiveDatabaseApis()
    {
        lock (_gate) return Array.AsReadOnly(_databaseApis.Values.ToArray());
    }

    public virtual IReadOnlyList<IBonTransactionApi> GetAllActiveTransactionApis()
    {
        lock (_gate) return Array.AsReadOnly(_transactionApis.Values.ToArray());
    }

    public virtual async Task CompleteAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            EnsureNotDisposed();
            if (State == BonUnitOfWorkState.Reserved && !IsRollbackOnly)
            {
                cancellationToken.ThrowIfCancellationRequested();
                SetState(BonUnitOfWorkState.Committed);
                return; // A request without an application operation has nothing to commit.
            }
            if (State != BonUnitOfWorkState.Active)
                throw new InvalidOperationException($"Cannot complete a unit of work in state {State}.");
            if (_saving != 0 || _creating != 0 || _participants != 0)
                throw new InvalidOperationException("Cannot complete while a resource operation or child participation is running.");
            SetState(BonUnitOfWorkState.Completing);
        }

        _completionFlow.Value = true;
        var afterCommit = new List<UnitOfWorkEventRecord>();
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, TimeoutToken);
            var token = linked.Token;
            await SaveChangesAsync(token).ConfigureAwait(false);

            var cycles = 0;
            while (LocalEvents.Count > 0 || DistributedEvents.Count > 0)
            {
                EnsureUsable();
                token.ThrowIfCancellationRequested();
                if (++cycles > _maxEventDispatchCycles)
                    throw new BonException($"Unit of work event dispatch exceeded {_maxEventDispatchCycles} cycles.");

                var local = Drain(LocalEvents);
                if (local.Length > 0)
                    await UnitOfWorkEventPublisher.PublishLocalEventsAsync(local, token).ConfigureAwait(false);
                var distributed = Drain(DistributedEvents);
                afterCommit.AddRange(distributed.Where(record => !record.UseOutbox));
                var outboxEvents = distributed.Where(record => record.UseOutbox).ToArray();
                if (outboxEvents.Length > 0)
                {
                    if (!_options!.IsTransactional) throw new InvalidOperationException("Transactional outbox events require a transactional unit of work.");
                    await UnitOfWorkEventPublisher.PublishDistributedEventsAsync(outboxEvents, token).ConfigureAwait(false);
                    if (GetAllActiveTransactionApis().Count == 0)
                        throw new InvalidOperationException("The outbox dispatcher did not enlist a transaction.");
                }

                await SaveChangesAsync(token).ConfigureAwait(false);
            }

            lock (_gate)
            {
                EnsureUsable();
                token.ThrowIfCancellationRequested();
                if (_participants != 0 || _creating != 0 || _saving != 0 ||
                    LocalEvents.Count != 0 || DistributedEvents.Count != 0)
                    throw new InvalidOperationException("Outstanding work at the commit boundary.");
                SetState(BonUnitOfWorkState.Committing);
            }
            await CommitTransactionsAsync(token).ConfigureAwait(false);
            Volatile.Write(ref _postCommitInProgress, 1);
            SetState(BonUnitOfWorkState.Committed);
        }
        catch (Exception failure)
        {
            _exception ??= failure;
            if (_committedTransactions.Count > 0) failure.Data["Bonyan.UnitOfWork.CommittedTransactionCount"] = _committedTransactions.Count;
            Volatile.Write(ref _rollbackOnly, 1);
            // Once commit has started, a provider exception can mean an unknown outcome.
            // Never attempt to roll back a transaction that was confirmed committed.
            await TryRollbackAfterFailureAsync(failure).ConfigureAwait(false);
            SetState(BonUnitOfWorkState.Faulted);
            throw;
        }
        finally { _completionFlow.Value = false; }

        // Direct distributed delivery and completion handlers run after the durable boundary.
        // They are best-effort; neither a cancellation nor a delivery failure can undo commit.
        try
        {
            var postCommitErrors = new List<Exception>();
            foreach (var record in afterCommit.OrderBy(record => record.EventOrder))
            {
                try { await UnitOfWorkEventPublisher.PublishDistributedEventsAsync([record], CancellationToken.None).ConfigureAwait(false); }
                catch (Exception failure) { postCommitErrors.Add(failure); }
            }
            try { await OnCompletedAsync().ConfigureAwait(false); }
            catch (AggregateException failure) { postCommitErrors.AddRange(failure.InnerExceptions); }
            catch (Exception failure) { postCommitErrors.Add(failure); }
            if (postCommitErrors.Count > 0)
                throw new AggregateException("The unit of work committed, but post-commit operations failed.", postCommitErrors);
        }
        finally { Volatile.Write(ref _postCommitInProgress, 0); }
    }

    private UnitOfWorkEventRecord[] Drain(List<UnitOfWorkEventRecord> events)
    {
        lock (_gate)
        {
            var snapshot = events.OrderBy(record => record.EventOrder).ToArray();
            events.Clear();
            return snapshot;
        }
    }

    public virtual async Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            EnsureNotDisposed();
            if (State is BonUnitOfWorkState.Committed or BonUnitOfWorkState.Completing or BonUnitOfWorkState.Committing or BonUnitOfWorkState.RollingBack)
                throw new InvalidOperationException($"Cannot roll back a unit of work in state {State}.");
            if (State == BonUnitOfWorkState.RolledBack || _rollbackAttempted) return;
            if (_saving != 0 || _creating != 0 || _participants != 0)
                throw new InvalidOperationException("Cannot roll back while a resource operation or child participation is running.");
            Volatile.Write(ref _rollbackOnly, 1);
            SetState(BonUnitOfWorkState.RollingBack);
            _rollbackAttempted = true;
        }

        try
        {
            // Cleanup must not be skipped because the operation's token was cancelled.
            await RollbackAllAsync(CancellationToken.None).ConfigureAwait(false);
            SetState(BonUnitOfWorkState.RolledBack);
        }
        catch (Exception failure)
        {
            _exception ??= failure;
            RecordCleanupFailure(failure);
            SetState(BonUnitOfWorkState.Faulted);
            throw;
        }
        finally
        {
            ClearPending();
        }
    }

    private async Task TryRollbackAfterFailureAsync(Exception primary)
    {
        _rollbackAttempted = true;
        try { await RollbackAllAsync(CancellationToken.None).ConfigureAwait(false); }
        catch (Exception cleanup) { RecordCleanupFailure(cleanup); primary.Data["Bonyan.UnitOfWork.RollbackError"] = cleanup; }
        finally { ClearPending(); }
    }

    public virtual IBonDatabaseApi? FindDatabaseApi(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        lock (_gate) { EnsureUsable(); return _databaseApis.GetValueOrDefault(key); }
    }

    public virtual void AddDatabaseApi(string key, IBonDatabaseApi api)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(api);
        lock (_gate)
        {
            EnsureUsable();
            if (_saving != 0 || _creating != 0) throw new InvalidOperationException("Cannot register a database during another resource operation.");
            if (_databaseApis.Values.Any(existing => ReferenceEquals(existing, api))) throw new InvalidOperationException("The database is already registered.");
            _databaseApis.Add(key, api);
        }
    }

    public virtual IBonDatabaseApi GetOrAddDatabaseApi(string key, Func<IBonDatabaseApi> factory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(factory);
        lock (_gate)
        {
            EnsureUsable();
            if (_databaseApis.TryGetValue(key, out var existing)) return existing;
            if (_creating != 0 || _saving != 0)
                throw new InvalidOperationException("Concurrent or recursive database creation is not supported.");
            _creating++;
            try
            {
                var api = factory() ?? throw new InvalidOperationException("The database factory returned null.");
                EnsureUsable();
                if (_databaseApis.Values.Any(existing => ReferenceEquals(existing, api))) throw new InvalidOperationException("The database is already registered.");
                _databaseApis.Add(key, api);
                return api;
            }
            catch (Exception failure)
            {
                MarkRollbackOnly(failure);
                throw;
            }
            finally { _creating--; }
        }
    }

    public virtual async Task<IBonDatabaseApi> GetOrAddDatabaseApiAsync(string key,
        Func<CancellationToken, Task<IBonDatabaseApi>> factory, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(factory);
        cancellationToken.ThrowIfCancellationRequested();
        if (_insideFactory.Value)
            throw new InvalidOperationException("A database factory cannot recursively resolve another database API.");
        lock (_gate)
        {
            EnsureUsable();
            if (_databaseApis.TryGetValue(key, out var cached)) return cached;
            if (_saving != 0) throw new InvalidOperationException("Cannot create a database during save.");
            _creating++;
        }
        var entered = false;
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, TimeoutToken);
            var token = linked.Token;
            await _databaseCreation.WaitAsync(token).ConfigureAwait(false);
            entered = true;
            lock (_gate)
            {
                EnsureUsable();
                if (_databaseApis.TryGetValue(key, out var existing)) return existing;
            }
            _insideFactory.Value = true;
            var api = await factory(token).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The database factory returned null.");
            lock (_gate)
            {
                EnsureUsable();
                if (_databaseApis.Values.Any(existing => ReferenceEquals(existing, api))) throw new InvalidOperationException("The database is already registered.");
                _databaseApis.Add(key, api);
            }
            token.ThrowIfCancellationRequested();
            return api;
        }
        catch (Exception failure)
        {
            MarkRollbackOnly(failure);
            throw;
        }
        finally
        {
            _insideFactory.Value = false;
            if (entered) _databaseCreation.Release();
            lock (_gate) { _creating--; }
        }
    }

    public virtual IBonTransactionApi? FindTransactionApi(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        lock (_gate) { EnsureUsable(); return _transactionApis.GetValueOrDefault(key); }
    }

    public virtual void AddTransactionApi(string key, IBonTransactionApi api)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(api);
        lock (_gate)
        {
            EnsureUsable();
            if (!_options!.IsTransactional)
                throw new InvalidOperationException("A nontransactional unit of work cannot enlist a transaction.");
            if (_transactionApis.Values.Any(existing => ReferenceEquals(existing, api)))
                throw new InvalidOperationException("The transaction is already enlisted.");
            if (_transactionApis.Count > 0 && !_options.AllowMultipleTransactions)
                throw new InvalidOperationException("Independent transactions require explicit AllowMultipleTransactions opt-in; atomic commit is not guaranteed.");
            _transactionApis.Add(key, api);
        }
    }

    public virtual IBonTransactionApi GetOrAddTransactionApi(string key, Func<IBonTransactionApi> factory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(factory);
        lock (_gate)
        {
            EnsureUsable();
            if (_transactionApis.TryGetValue(key, out var existing)) return existing;
            if (!_options!.IsTransactional || _transactionApis.Count > 0 && !_options.AllowMultipleTransactions)
                throw new InvalidOperationException("The transaction cannot be enlisted in this unit of work.");
            var api = factory() ?? throw new InvalidOperationException("The transaction factory returned null.");
            AddTransactionApi(key, api);
            return api;
        }
    }

    public virtual void OnCompleted(Func<Task> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        lock (_gate) { EnsureUsable(); CompletedHandlers.Add(handler); }
    }

    public virtual void AddOrReplaceLocalEvent(UnitOfWorkEventRecord eventRecord,
        Predicate<UnitOfWorkEventRecord>? replacementSelector = null)
        => AddOrReplaceEvent(LocalEvents, eventRecord, replacementSelector);

    public virtual void AddOrReplaceDistributedEvent(UnitOfWorkEventRecord eventRecord,
        Predicate<UnitOfWorkEventRecord>? replacementSelector = null)
        => AddOrReplaceEvent(DistributedEvents, eventRecord, replacementSelector);

    public virtual void AddOrReplaceEvent(List<UnitOfWorkEventRecord> eventRecords,
        UnitOfWorkEventRecord eventRecord, Predicate<UnitOfWorkEventRecord>? replacementSelector = null)
    {
        ArgumentNullException.ThrowIfNull(eventRecords);
        ArgumentNullException.ThrowIfNull(eventRecord);
        lock (_gate)
        {
            EnsureUsable();
            var index = replacementSelector is null ? -1 : eventRecords.FindIndex(replacementSelector);
            if (index < 0) eventRecords.Add(eventRecord);
            else eventRecords[index] = eventRecord;
        }
    }

    protected virtual async Task OnCompletedAsync()
    {
        var errors = new List<Exception>();
        foreach (var handler in CompletedHandlers.ToArray())
        {
            try { await handler().ConfigureAwait(false); }
            catch (Exception failure) { errors.Add(failure); }
        }
        if (errors.Count > 0)
            throw new AggregateException("The transaction committed, but post-commit handlers failed.", errors);
    }

    protected virtual void OnFailed() => Notify(Failed, new UnitOfWorkFailedEventArgs(this, _exception, _rollbackAttempted));
    protected virtual void OnDisposed() => Notify(Disposed, new UnitOfWorkEventArgs(this));

    private void Notify<T>(EventHandler<T>? handlers, T args) where T : EventArgs
    {
        if (handlers is null) return;
        foreach (EventHandler<T> handler in handlers.GetInvocationList())
        {
            try { handler(this, args); }
            catch (Exception failure) { RecordCleanupFailure(failure); }
        }
    }

    public virtual void Dispose()
    {
        if (!IsDisposed) Nito.AsyncEx.AsyncContext.Run(() => DisposeAsync().AsTask());
    }

    public virtual async ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            if (IsDisposed) return;
            if (State is BonUnitOfWorkState.Completing or BonUnitOfWorkState.Committing or BonUnitOfWorkState.RollingBack || _saving != 0 || _creating != 0 || _postCommitInProgress != 0 || _participants != 0)
                throw new InvalidOperationException("Await in-flight unit of work operations before disposal.");
            Volatile.Write(ref _disposed, 1);
        }

        try
        {
            if (!IsCompleted && !_rollbackAttempted)
            {
                _rollbackAttempted = true;
                Volatile.Write(ref _rollbackOnly, 1);
                try
                {
                    await RollbackAllAsync(CancellationToken.None).ConfigureAwait(false);
                    SetState(BonUnitOfWorkState.RolledBack);
                }
                catch (Exception failure)
                {
                    _exception ??= failure;
                    SetState(BonUnitOfWorkState.Faulted);
                    RecordCleanupFailure(failure);
                }
            }

            foreach (var transaction in GetAllActiveTransactionApis().Reverse())
            {
                try { await transaction.DisposeAsync().ConfigureAwait(false); }
                catch (Exception failure) { RecordCleanupFailure(failure); }
            }
            if (!IsCompleted) OnFailed();
        }
        finally
        {
            ClearPending();
            _deadline?.Dispose();
            _databaseCreation.Dispose();
            lock (_gate) { _databaseApis.Clear(); _transactionApis.Clear(); _committedTransactions.Clear(); Items.Clear(); }
            OnDisposed();
            if (_disposeScope is { } disposeScope)
            {
                _disposeScope = null;
                try { await disposeScope().ConfigureAwait(false); }
                catch (Exception failure) { RecordCleanupFailure(failure); }
            }
        }
    }

    protected virtual async Task RollbackAllAsync(CancellationToken cancellationToken)
    {
        var errors = new List<Exception>();
        foreach (var transaction in GetAllActiveTransactionApis().Reverse())
        {
            if (_committedTransactions.Contains(transaction)) continue;
            try { await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false); }
            catch (Exception failure) { errors.Add(failure); }
        }
        foreach (var database in GetAllActiveDatabaseApis().OfType<ISupportsRollback>().Reverse())
        {
            try { await database.RollbackAsync(cancellationToken).ConfigureAwait(false); }
            catch (Exception failure) { errors.Add(failure); }
        }
        if (errors.Count > 0) throw new AggregateException("One or more rollback operations failed.", errors);
    }

    protected virtual async Task CommitTransactionsAsync(CancellationToken cancellationToken)
    {
        foreach (var transaction in GetAllActiveTransactionApis())
        {
            cancellationToken.ThrowIfCancellationRequested();
            try { await transaction.CommitAsync(cancellationToken).ConfigureAwait(false); }
            catch (Exception failure)
            {
                failure.Data["Bonyan.UnitOfWork.CommitOutcomeUnknown"] = true;
                failure.Data["Bonyan.UnitOfWork.CommittedTransactionCount"] = _committedTransactions.Count;
                throw;
            }
            _committedTransactions.Add(transaction);
        }
    }

    private void RecordCleanupFailure(Exception failure)
    {
        lock (_gate) _cleanupErrors.Add(failure);
        _logger?.LogError(failure, "Unit of work {Id} cleanup failed.", Id);
    }

    private void ClearPending()
    {
        lock (_gate) { LocalEvents.Clear(); DistributedEvents.Clear(); CompletedHandlers.Clear(); }
    }

    private void EnsureNotDisposed() => ObjectDisposedException.ThrowIf(IsDisposed, this);

    private void EnsureUsable()
    {
        EnsureNotDisposed();
        if (State is not (BonUnitOfWorkState.Active or BonUnitOfWorkState.Completing))
            throw new InvalidOperationException($"Unit of work is not active ({State}).");
        if (State == BonUnitOfWorkState.Completing && !_completionFlow.Value)
            throw new InvalidOperationException("Only the completion execution flow may access a completing unit of work.");
        if (IsRollbackOnly)
            throw new InvalidOperationException("The unit of work is marked rollback-only.", _exception);
        TimeoutToken.ThrowIfCancellationRequested();
    }

    private void SetState(BonUnitOfWorkState state) => Volatile.Write(ref _state, (int)state);

    public override string ToString() => $"[UnitOfWork {Id}: {State}]";
}
