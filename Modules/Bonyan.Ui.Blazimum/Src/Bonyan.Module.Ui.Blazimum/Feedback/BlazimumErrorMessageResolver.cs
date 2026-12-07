using Bonyan.Http.Client;

namespace Bonyan.Ui.Blazimum.Feedback;

public class BlazimumErrorMessageResolver : IBlazimumErrorMessageResolver
{
    public virtual string Resolve(Exception exception, string? fallbackMessage = null)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return exception switch
        {
            BonRemoteServiceException remote => ResolveRemote(remote, fallbackMessage),
            TaskCanceledException => "The request took too long. Please try again.",
            HttpRequestException => "The server could not be reached. Check your connection and try again.",
            UnauthorizedAccessException => "Authentication is required. Please sign in again.",
            ArgumentException => fallbackMessage ?? "Some of the provided information is invalid.",
            _ => fallbackMessage ?? "Something went wrong. Please try again."
        };
    }

    protected virtual string ResolveRemote(
        BonRemoteServiceException exception,
        string? fallbackMessage)
    {
        var validationMessage = exception.Error?.ValidationErrors
            .SelectMany(item => item.Value)
            .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message));

        if (!string.IsNullOrWhiteSpace(validationMessage))
        {
            return validationMessage;
        }

        var remoteMessage = GetSafeRemoteMessage(exception);
        if (string.Equals(
                exception.Error?.Code,
                "ACCOUNT_LOCKED",
                StringComparison.OrdinalIgnoreCase))
        {
            return remoteMessage ?? "This account is locked. Contact an administrator for help.";
        }

        if (string.Equals(
                exception.Error?.Code,
                "INVALID_ARGUMENT",
                StringComparison.OrdinalIgnoreCase))
        {
            return fallbackMessage ?? "Some of the submitted information is invalid.";
        }

        var statusCode = exception.StatusCode.HasValue
            ? (int)exception.StatusCode.Value
            : 0;
        return statusCode switch
        {
            400 => remoteMessage ?? "Some of the submitted information is invalid.",
            401 => remoteMessage ?? "Your credentials are invalid or your session has expired.",
            403 => "You do not have permission to perform this action.",
            404 => remoteMessage ?? "The requested resource was not found.",
            409 => remoteMessage ??
                   "The request conflicts with the current state. Refresh and try again.",
            422 => remoteMessage ?? "Some of the submitted information could not be accepted.",
            429 => "Too many requests were sent. Please wait and try again.",
            503 => "The service is temporarily unavailable. Please try again later.",
            >= 500 =>
                "The server encountered a problem. Please try again later.",
            _ => remoteMessage ?? fallbackMessage ?? "The request could not be completed."
        };
    }

    private static string? GetSafeRemoteMessage(BonRemoteServiceException exception)
    {
        var message = exception.Error?.Message?.Trim();
        if (string.IsNullOrWhiteSpace(message) ||
            message.Length > 500 ||
            (exception.StatusCode.HasValue && (int)exception.StatusCode.Value >= 500))
        {
            return null;
        }

        return message;
    }
}
