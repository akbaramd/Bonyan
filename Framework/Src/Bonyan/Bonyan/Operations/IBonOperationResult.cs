namespace Bonyan.Operations;

/// <summary>An operation outcome whose failure must prevent its surrounding transaction from committing.</summary>
public interface IBonOperationResult
{
    bool IsSuccess { get; }
}
