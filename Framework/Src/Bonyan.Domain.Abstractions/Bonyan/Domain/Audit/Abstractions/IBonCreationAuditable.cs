namespace Bonyan.Domain.Audit.Abstractions;

/// <summary>Records the UTC creation time of a domain object.</summary>
public interface IBonCreationAuditable
{
    DateTime CreatedAt { get; set; }
}
