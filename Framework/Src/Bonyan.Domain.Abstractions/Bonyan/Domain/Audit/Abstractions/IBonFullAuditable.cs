namespace Bonyan.Domain.Audit.Abstractions;

public interface IBonFullAuditable : IBonCreationAuditable, IBonModificationAuditable, IBonSoftDeleteAuditable
{
}