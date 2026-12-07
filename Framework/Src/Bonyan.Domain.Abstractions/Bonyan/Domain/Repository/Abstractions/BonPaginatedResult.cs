namespace Bonyan.Domain.Repository.Abstractions;

/// <summary>A materialized page and the total size of its filtered result set.</summary>
public class BonPaginatedResult<T>
{
    public IEnumerable<T> Results { get; }
    public int Skip { get; }
    public int Take { get; }
    public int Page => Take == 0 ? 1 : checked(Skip / Take + 1);
    public int TotalCount { get; }
    public int TotalPages => Take == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / Take);

    public BonPaginatedResult(IEnumerable<T> results, int skip, int take, int totalCount)
    {
        ArgumentNullException.ThrowIfNull(results);
        ArgumentOutOfRangeException.ThrowIfNegative(skip);
        ArgumentOutOfRangeException.ThrowIfNegative(take);
        ArgumentOutOfRangeException.ThrowIfNegative(totalCount);

        Results = Array.AsReadOnly(results.ToArray());
        Skip = skip;
        Take = take;
        TotalCount = totalCount;
    }
}
