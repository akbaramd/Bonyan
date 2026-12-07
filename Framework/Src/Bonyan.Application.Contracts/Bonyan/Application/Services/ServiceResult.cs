using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace Bonyan.Application.Services;

/// <summary>An expected application outcome, independent of the transport and logging infrastructure.</summary>
public class ServiceResult : Bonyan.Operations.IBonOperationResult
{
    [JsonConstructor]
    public ServiceResult(bool isSuccess, string? errorMessage = null, string? errorCode = null,
        IReadOnlyList<string>? validationErrors = null, IReadOnlyDictionary<string, string>? validationDetails = null,
        IReadOnlyList<ServiceResult>? innerResults = null, DateTime timestamp = default, string? correlationId = null)
    {
        if (innerResults?.Any(result => result is null) == true)
            throw new ArgumentException("Inner results cannot contain null.", nameof(innerResults));
        if (!isSuccess)
            ArgumentException.ThrowIfNullOrWhiteSpace(errorMessage);
        else if (errorMessage is not null || errorCode is not null ||
                 validationErrors is { Count: > 0 } || validationDetails is { Count: > 0 } ||
                 innerResults?.Any(result => result.IsFailure) == true)
            throw new ArgumentException("A successful result cannot contain errors.");

        IsSuccess = isSuccess;
        ErrorMessage = errorMessage;
        ErrorCode = errorCode;
        ValidationErrors = Array.AsReadOnly(validationErrors?.ToArray() ?? []);
        ValidationDetails = new ReadOnlyDictionary<string, string>(
            new Dictionary<string, string>(validationDetails ?? new Dictionary<string, string>(), StringComparer.Ordinal));
        InnerResults = Array.AsReadOnly(innerResults?.ToArray() ?? []);
        Timestamp = timestamp == default ? DateTime.UtcNow : timestamp;
        CorrelationId = correlationId;
    }

    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public string? ErrorMessage { get; }
    public string? ErrorCode { get; }
    public IReadOnlyList<string> ValidationErrors { get; private set; }
    public IReadOnlyDictionary<string, string> ValidationDetails { get; private set; }
    public IReadOnlyList<ServiceResult> InnerResults { get; private set; }
    public DateTime Timestamp { get; }
    public string? CorrelationId { get; private set; }

    public static ServiceResult Success() => new(true);

    public static ServiceResult Failure(string errorMessage, string? errorCode = null,
        IReadOnlyList<string>? validationErrors = null, IReadOnlyDictionary<string, string>? validationDetails = null)
        => new(false, errorMessage, errorCode, validationErrors, validationDetails);

    public ServiceResult WithCorrelationId(string correlationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);
        CorrelationId = correlationId;
        return this;
    }

    public ServiceResult AddValidationError(string error)
    {
        EnsureFailure();
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        ValidationErrors = Array.AsReadOnly(ValidationErrors.Append(error).ToArray());
        return this;
    }

    public ServiceResult AddValidationDetail(string fieldName, string errorDetail)
    {
        EnsureFailure();
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldName);
        ArgumentException.ThrowIfNullOrWhiteSpace(errorDetail);
        var details = new Dictionary<string, string>(ValidationDetails, StringComparer.Ordinal)
        {
            [fieldName] = errorDetail
        };
        ValidationDetails = new ReadOnlyDictionary<string, string>(details);
        return this;
    }

    public ServiceResult AddInnerResult(ServiceResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.IsFailure) EnsureFailure();
        if (ContainsReference(result, this))
            throw new ArgumentException("A result cannot contain itself, directly or indirectly.", nameof(result));
        InnerResults = Array.AsReadOnly(InnerResults.Append(result).ToArray());
        return this;
    }

    private static bool ContainsReference(ServiceResult root, ServiceResult target)
        => ReferenceEquals(root, target) || root.InnerResults.Any(child => ContainsReference(child, target));

    private void EnsureFailure()
    {
        if (IsSuccess) throw new InvalidOperationException("Errors can only be added to a failure result.");
    }

    /// <summary>Preserves each child result and merges duplicate validation fields without losing messages.</summary>
    public static ServiceResult Aggregate(IEnumerable<ServiceResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        var children = results.ToArray();
        if (children.Any(result => result is null))
            throw new ArgumentException("Results cannot contain null.", nameof(results));

        if (children.All(result => result.IsSuccess))
            return new(true, innerResults: children);

        var failures = children.Where(result => result.IsFailure).ToArray();
        var details = failures.SelectMany(result => result.ValidationDetails)
            .GroupBy(pair => pair.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => string.Join("; ", group.Select(pair => pair.Value).Distinct()), StringComparer.Ordinal);
        return new(false, "One or more operations failed.", "AggregateFailure",
            failures.SelectMany(result => result.ValidationErrors).Distinct().ToArray(), details, children);
    }

    public override string ToString() => IsSuccess ? "Success" : $"Failure: {ErrorCode} - {ErrorMessage}";
}

/// <summary>An application outcome with a result value on success. Failure has no usable result.</summary>
public class ServiceResult<T> : ServiceResult
{
    [JsonConstructor]
    public ServiceResult(T? result, bool isSuccess, string? errorMessage = null, string? errorCode = null,
        IReadOnlyList<string>? validationErrors = null, IReadOnlyDictionary<string, string>? validationDetails = null,
        IReadOnlyList<ServiceResult>? innerResults = null, DateTime timestamp = default, string? correlationId = null)
        : base(isSuccess, errorMessage, errorCode, validationErrors, validationDetails, innerResults, timestamp, correlationId)
    {
        if (isSuccess)
            ArgumentNullException.ThrowIfNull(result);
        Result = isSuccess ? result! : default!;
    }

    // Keep the existing wire shape. Check IsSuccess or TryGetResult before consuming Result.
    public T Result { get; }

    public static ServiceResult<T> Success(T value) => new(value, true);

    public static new ServiceResult<T> Failure(string errorMessage, string? errorCode = null,
        IReadOnlyList<string>? validationErrors = null, IReadOnlyDictionary<string, string>? validationDetails = null)
        => new(default, false, errorMessage, errorCode, validationErrors, validationDetails);

    public bool TryGetResult([MaybeNullWhen(false)] out T result)
    {
        result = Result;
        return IsSuccess;
    }

    public new ServiceResult<T> AddValidationError(string error) { base.AddValidationError(error); return this; }
    public new ServiceResult<T> AddValidationDetail(string fieldName, string errorDetail) { base.AddValidationDetail(fieldName, errorDetail); return this; }
    public new ServiceResult<T> WithCorrelationId(string correlationId) { base.WithCorrelationId(correlationId); return this; }
    public new ServiceResult<T> AddInnerResult(ServiceResult result) { base.AddInnerResult(result); return this; }

    public ServiceResult<TU> Map<TU>(Func<T, TU> mapper)
    {
        ArgumentNullException.ThrowIfNull(mapper);
        return new(IsSuccess ? mapper(Result) : default, IsSuccess, ErrorMessage, ErrorCode,
            ValidationErrors, ValidationDetails, InnerResults, Timestamp, CorrelationId);
    }

    public async Task<ServiceResult<TU>> BindAsync<TU>(Func<T, Task<ServiceResult<TU>>> binder)
    {
        ArgumentNullException.ThrowIfNull(binder);
        return IsSuccess
            ? await binder(Result) ?? throw new InvalidOperationException("The binder returned null.")
            : ServiceResult<TU>.FromServiceResult(this);
    }

    public static ServiceResult ToServiceResult(ServiceResult<T> result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return new(result.IsSuccess, result.ErrorMessage, result.ErrorCode, result.ValidationErrors,
            result.ValidationDetails, result.InnerResults, result.Timestamp, result.CorrelationId);
    }

    public static ServiceResult<T> FromServiceResult(ServiceResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result is ServiceResult<T> typed) return typed;
        if (result.IsSuccess)
            throw new InvalidOperationException("A successful untyped result cannot supply a typed value.");
        return new(default, false, result.ErrorMessage, result.ErrorCode, result.ValidationErrors,
            result.ValidationDetails, result.InnerResults, result.Timestamp, result.CorrelationId);
    }
}
