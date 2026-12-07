using System.Net;

namespace Bonyan.Http.Client;

public sealed class BonRemoteServiceException : HttpRequestException
{
    public BonRemoteServiceException(
        HttpStatusCode statusCode,
        string? responseBody,
        string message,
        BonRemoteServiceError? error = null)
        : base(message, null, statusCode)
    {
        ResponseBody = responseBody;
        Error = error;
    }

    public string? ResponseBody { get; }

    /// <summary>
    /// Structured, safely parsed error returned by the remote Bonyan service.
    /// The raw response remains available for diagnostics but should not be
    /// rendered directly in a user interface.
    /// </summary>
    public BonRemoteServiceError? Error { get; }
}
