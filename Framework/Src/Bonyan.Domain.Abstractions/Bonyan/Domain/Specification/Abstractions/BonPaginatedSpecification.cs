namespace Bonyan.Domain.Specification.Abstractions;

/// <summary>A query specification with a non-negative offset and page size.</summary>
public abstract class BonPaginatedSpecification<T> : IBonSpecification<T> where T : class
{
    protected BonPaginatedSpecification(int skip, int take)
    {
        Skip = skip;
        Take = take;
    }

    /// <summary>Maximum number of results. Zero requests an empty page.</summary>
    public int Take
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    }

    /// <summary>Number of filtered results to skip.</summary>
    public int Skip
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    }

    /// <inheritdoc />
    public abstract void Handle(IBonSpecificationContext<T> context);
}
