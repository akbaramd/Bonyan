namespace Bonyan.Domain.Specification.Abstractions;

/// <summary>A paginated query sorted by a public property path.</summary>
public abstract class BonPaginatedAndSortableSpecification<T> : BonPaginatedSpecification<T> where T : class
{
    protected BonPaginatedAndSortableSpecification(int skip, int take, string sortBy, string? sortDirection)
        : base(skip, take)
    {
        SortBy = sortBy;
        SortDirection = sortDirection ?? "asc";
    }

    /// <summary>A property path, not an arbitrary query expression.</summary>
    public string SortBy
    {
        get;
        init
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            foreach (var segment in value.Split('.'))
            {
                if (segment.Length == 0 || !char.IsLetter(segment[0]) && segment[0] != '_' ||
                    segment.Any(character => !char.IsLetterOrDigit(character) && character != '_'))
                    throw new ArgumentException("SortBy must be a property path.", nameof(value));
            }
            field = value;
        }
    } = null!;

    public string SortDirection
    {
        get;
        init => field = value?.ToLowerInvariant() switch
        {
            "asc" or null or "" => "asc",
            "desc" => "desc",
            _ => throw new ArgumentException("SortDirection must be asc or desc.", nameof(value))
        };
    } = "asc";
}
