using System.Data;

namespace Bonyan.UnitOfWork;

/// <summary>Options used when opening a unit of work. The owner takes a validated snapshot.</summary>
public class BonUnitOfWorkOptions : IBonUnitOfWorkOptions
{
    public bool IsTransactional { get; set; }
    public IsolationLevel? IsolationLevel { get; set; }

    /// <summary>Cooperative deadline in milliseconds, starting at initialization.</summary>
    public int? Timeout { get; set; }

    /// <summary>
    /// Opts in to sequential commits of independent transactions. This is not distributed atomicity.
    /// </summary>
    public bool AllowMultipleTransactions { get; set; }

    public BonUnitOfWorkOptions() { }

    public BonUnitOfWorkOptions(bool isTransactional = false, IsolationLevel? isolationLevel = null, int? timeout = null)
    {
        IsTransactional = isTransactional;
        IsolationLevel = isolationLevel;
        Timeout = timeout;
    }

    public BonUnitOfWorkOptions Clone() => new(IsTransactional, IsolationLevel, Timeout)
    {
        AllowMultipleTransactions = AllowMultipleTransactions
    };

    internal void Validate()
    {
        if (Timeout is <= 0)
            throw new ArgumentOutOfRangeException(nameof(Timeout), "Timeout must be positive.");
        if (IsolationLevel is { } level && !Enum.IsDefined(level))
            throw new ArgumentOutOfRangeException(nameof(IsolationLevel));
    }
}
