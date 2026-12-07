using System.Data;
using Bonyan.Exceptions;

namespace Bonyan.UnitOfWork;

/// <summary>
/// Global (default) unit of work options
/// </summary>
public class BonUnitOfWorkDefaultOptions
{
    /// <summary>
    /// Default value: <see cref="UnitOfWorkTransactionBehavior.Auto"/>.
    /// </summary>
    public UnitOfWorkTransactionBehavior TransactionBehavior { get; set; } = UnitOfWorkTransactionBehavior.Auto;

    public IsolationLevel? IsolationLevel { get; set; }

    public int? Timeout { get; set; }

    /// <summary>Explicitly allow non-atomic sequential commits across independent transactions.</summary>
    public bool AllowMultipleTransactions { get; set; }

    /// <summary>
    /// Maximum number of save/publish cycles allowed while event handlers generate
    /// additional unit-of-work events. Prevents an accidental endless event loop.
    /// </summary>
    public int MaxEventDispatchCycles { get; set; } = 100;

    internal BonUnitOfWorkOptions Normalize(BonUnitOfWorkOptions options)
    {
        if (options.IsolationLevel == null)
        {
            options.IsolationLevel = IsolationLevel;
        }

        if (options.Timeout == null)
        {
            options.Timeout = Timeout;
        }

        options.AllowMultipleTransactions |= AllowMultipleTransactions;
        options.Validate();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxEventDispatchCycles);
        return options;
    }

    public bool CalculateIsTransactional(bool autoValue)
    {
        switch (TransactionBehavior)
        {
            case UnitOfWorkTransactionBehavior.Enabled:
                return true;
            case UnitOfWorkTransactionBehavior.Disabled:
                return false;
            case UnitOfWorkTransactionBehavior.Auto:
                return autoValue;
            default:
                throw new BonException("Not implemented TransactionBehavior value: " + TransactionBehavior);
        }
    }
}
