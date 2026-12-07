namespace Bonyan.Application.Exceptions;

/// <summary>Classifies expected use-case errors without depending on HTTP status codes.</summary>
public enum BonApplicationErrorKind
{
    InvalidInput,
    NotFound,
    Conflict,
    Unauthenticated,
    Forbidden
}

/// <summary>An expected application error that can be translated by the transport boundary.</summary>
public class BonApplicationException : Exception
{
    public BonApplicationException(BonApplicationErrorKind kind,
        string message = "The application operation could not be completed.",
        string errorCode = "Global", object? parameters = null, Exception? innerException = null)
        : base(message, innerException)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        Kind = kind;
        ErrorCode = errorCode;
        Parameters = parameters;
    }

    public BonApplicationErrorKind Kind { get; }
    public string ErrorCode { get; }
    public object? Parameters { get; }
}
