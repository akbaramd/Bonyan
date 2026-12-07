namespace Bonyan.Domain.Audit.Abstractions;

public interface IBonModificationAuditable
{
    DateTime? ModifiedAt { get;set;  }
}