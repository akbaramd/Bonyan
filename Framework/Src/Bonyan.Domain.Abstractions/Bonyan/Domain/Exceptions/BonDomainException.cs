namespace Bonyan.Domain.Exceptions;

public class BonDomainException(
    string message = "A domain rule was violated.",
    string errorCode = "Global",
    object? parameters = null)
    : Exception(message)
{
    public string ErrorCode { get; set; } = errorCode;
    public object? Parameters { get; set; } = parameters;
}
