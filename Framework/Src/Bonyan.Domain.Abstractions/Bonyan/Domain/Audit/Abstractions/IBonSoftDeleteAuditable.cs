namespace Bonyan.Domain.Audit.Abstractions;

/// <summary>Describes reversible deletion state and its UTC timestamp.</summary>
public interface IBonSoftDeleteAuditable
{
    bool IsDeleted { get; set; }
    DateTime? DeletedAt { get; set; }
}
