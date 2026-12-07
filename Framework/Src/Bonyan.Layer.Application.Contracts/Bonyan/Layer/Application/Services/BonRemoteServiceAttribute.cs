namespace Bonyan.Layer.Application.Services;

/// <summary>
/// Controls whether an application service, contract, or method is exposed by
/// the conventional HTTP API system.
/// </summary>
[AttributeUsage(
    AttributeTargets.Class | AttributeTargets.Interface | AttributeTargets.Method,
    AllowMultiple = false,
    Inherited = true)]
public sealed class BonRemoteServiceAttribute : Attribute
{
    public BonRemoteServiceAttribute(bool isEnabled = true)
    {
        IsEnabled = isEnabled;
    }

    /// <summary>
    /// Enables or disables the HTTP endpoint.
    /// </summary>
    public bool IsEnabled { get; }

    /// <summary>
    /// Controls whether the service or method is included in API metadata.
    /// The endpoint remains callable when metadata is disabled.
    /// </summary>
    public bool IsMetadataEnabled { get; init; } = true;

    /// <summary>
    /// Overrides the normalized service name used in the URL.
    /// </summary>
    public string? Name { get; init; }
}
