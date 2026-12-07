namespace Bonyan.Layer.Application.Services;

/// <summary>
/// Overrides the conventional HTTP method or route for one remote service method
/// without introducing an ASP.NET Core dependency into the application contracts.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class BonRemoteActionAttribute : Attribute
{
    public BonRemoteActionAttribute(string? httpMethod = null, string? route = null)
    {
        HttpMethod = httpMethod;
        Route = route;
    }

    public string? HttpMethod { get; }

    /// <summary>
    /// A route relative to the service root. Routes beginning with '/' or '~/'
    /// are treated as absolute application routes.
    /// </summary>
    public string? Route { get; }
}
