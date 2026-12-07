namespace Bonyan.Domain.Audit.Abstractions;

/// <summary>Combines creation, modification and reversible deletion metadata.</summary>
public interface IBonFullAuditable : IBonCreationAuditable, IBonModificationAuditable, IBonSoftDeleteAuditable;
