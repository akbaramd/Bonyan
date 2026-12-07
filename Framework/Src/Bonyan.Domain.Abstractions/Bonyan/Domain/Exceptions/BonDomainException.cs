namespace Bonyan.Domain.Exceptions;

/// <summary>Reports a violated business invariant independently of HTTP or persistence.</summary>
public class BonDomainException : Exception
{
    public BonDomainException(
        string message = "A domain rule was violated.",
        string errorCode = "Global",
        object? parameters = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        ErrorCode = errorCode;
        Parameters = parameters;
    }

    public string ErrorCode { get; }
    public object? Parameters { get; }
}
