using System.Diagnostics.CodeAnalysis;
using Bonyan.Domain.Exceptions;

namespace Bonyan.Domain.DomainService;

/// <summary>Represents an expected business operation outcome, not a transport response.</summary>
public class BonDomainResult
{
    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public string? ErrorMessage { get; }
    public string? ErrorCode { get; }

    protected BonDomainResult(bool isSuccess, string? errorMessage = null, string? errorCode = null)
    {
        if (isSuccess)
        {
            if (errorMessage is not null || errorCode is not null)
                throw new ArgumentException("A successful result cannot contain an error.");
        }
        else
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(errorMessage);
            ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        }

        IsSuccess = isSuccess;
        ErrorMessage = errorMessage;
        ErrorCode = errorCode;
    }

    public static BonDomainResult Success() => new(true);

    public static BonDomainResult Failure(string errorMessage, string errorCode = "Global")
        => new(false, errorMessage, errorCode);

    /// <summary>Throws the business error if the operation failed.</summary>
    public void EnsureSuccess()
    {
        if (IsFailure)
            throw new BonDomainException(ErrorMessage!, ErrorCode!);
    }
}

/// <summary>A business operation outcome with a value available only on success.</summary>
public class BonDomainResult<T> : BonDomainResult
{
    private readonly T _value;

    private BonDomainResult(T value, bool isSuccess, string? errorMessage = null, string? errorCode = null)
        : base(isSuccess, errorMessage, errorCode) => _value = value;

    /// <summary>Gets the successful value; throws on failure.</summary>
    public T Value
    {
        get
        {
            EnsureSuccess();
            return _value;
        }
    }

    public static BonDomainResult<T> Success(T value) => new(value, true);

    public static new BonDomainResult<T> Failure(string errorMessage, string errorCode = "Global")
        => new(default!, false, errorMessage, errorCode);

    /// <summary>Retrieves a value without throwing. A successful nullable value may be null.</summary>
    public bool TryGetValue([MaybeNullWhen(false)] out T value)
    {
        value = _value;
        return IsSuccess;
    }
}
