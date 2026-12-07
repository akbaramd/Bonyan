using System.Data;

namespace Bonyan.UnitOfWork;

public interface IBonUnitOfWorkOptions
{
    bool IsTransactional { get; }

    IsolationLevel? IsolationLevel { get; }

    /// <summary>
    /// Milliseconds
    /// </summary>
    int? Timeout { get; }

    bool AllowMultipleTransactions { get; }
}
