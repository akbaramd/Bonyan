namespace Bonyan.Domain.Audit.Abstractions;

/// <summary>Records the UTC time of the most recent modification, if any.</summary>
public interface IBonModificationAuditable
{
    DateTime? ModifiedAt { get; set; }
}
