using System.ComponentModel.DataAnnotations;

namespace Bonyan.Application.Dto;

/// <summary>A bounded page request. Zero explicitly requests an empty page.</summary>
public class BonPaginateDto : IBonPaginateDto
{
    public const int MaxPageSize = 1000;

    [Range(0, int.MaxValue)]
    public int Skip { get; set; }

    [Range(0, MaxPageSize)]
    public int Take { get; set; } = 20;
}

public class BonFilterAndPaginateDto : BonPaginateDto
{
    public string? Search { get; set; }
}
