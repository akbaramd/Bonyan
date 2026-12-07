namespace Bonyan.EntityFrameworkCore;

/// <summary>Controls EF Core change tracking for a repository instance.</summary>
public interface IEfCoreRepositoryTracking
{
    bool? IsChangeTrackingEnabled { get; set; }
}
