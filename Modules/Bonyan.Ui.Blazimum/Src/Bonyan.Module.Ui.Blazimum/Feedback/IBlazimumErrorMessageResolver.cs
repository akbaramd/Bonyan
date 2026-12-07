namespace Bonyan.Ui.Blazimum.Feedback;

/// <summary>
/// Converts technical client exceptions into messages that are safe and useful
/// to display. Applications can replace this service to localize messages or
/// apply product-specific error-code mappings.
/// </summary>
public interface IBlazimumErrorMessageResolver
{
    string Resolve(Exception exception, string? fallbackMessage = null);
}
