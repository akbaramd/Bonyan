namespace Bonyan.Layer.Application.Services;

/// <summary>
/// Marks a service contract as remotely callable. Application services inherit
/// this marker so an HTTP host can expose them without hand-written controllers.
/// </summary>
public interface IBonRemoteService
{
}
