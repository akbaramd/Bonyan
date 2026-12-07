using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Bonyan.Application.Dto;
using Bonyan.Application.Exceptions;
using Bonyan.Application.Services;
using Bonyan.Domain.Repository.Abstractions;

namespace Bonyan.Application.Contracts.Tests;

public sealed class ApplicationContractTests
{
    [Fact]
    public void ContractAssemblyDoesNotReferenceServerInfrastructure()
    {
        Assert.DoesNotContain(typeof(IBonApplicationService).Assembly.GetReferencedAssemblies(), reference =>
            reference.Name!.StartsWith("Microsoft.AspNetCore") ||
            reference.Name.StartsWith("Microsoft.EntityFrameworkCore") ||
            reference.Name is "Bonyan.UnitOfWork" or "Bonyan.Validation" or "Bonyan.MultiTenant" or "AutoMapper");
        Assert.Empty(typeof(IBonApplicationService).GetProperties());
    }

    [Fact]
    public async Task FailureTransformationsPreserveAllMetadataWithoutInvokingCallbacks()
    {
        var failed = ServiceResult<int>.Failure("invalid", "Input")
            .AddValidationError("required").AddValidationDetail("Name", "required")
            .WithCorrelationId("correlation").AddInnerResult(ServiceResult.Failure("child"));
        var mapped = failed.Map<string>(_ => throw new InvalidOperationException());
        var bound = await failed.BindAsync<string>(_ => throw new InvalidOperationException());
        foreach (var result in new[] { mapped, bound })
        {
            Assert.True(result.IsFailure);
            Assert.Equal("Input", result.ErrorCode);
            Assert.Equal("correlation", result.CorrelationId);
            Assert.Equal(failed.Timestamp, result.Timestamp);
            Assert.Equal("required", Assert.Single(result.ValidationErrors));
            Assert.Equal("required", result.ValidationDetails["Name"]);
            Assert.Single(result.InnerResults);
            Assert.False(result.TryGetResult(out _));
        }
    }

    [Fact]
    public void AggregatePreservesDuplicateFieldErrorsAndChildren()
    {
        var first = ServiceResult.Failure("first").AddValidationDetail("Name", "required");
        var second = ServiceResult.Failure("second").AddValidationDetail("Name", "too short");
        var result = ServiceResult.Aggregate([first, second]);
        Assert.True(result.IsFailure);
        Assert.Equal("required; too short", result.ValidationDetails["Name"]);
        Assert.Equal(2, result.InnerResults.Count);
        Assert.Throws<ArgumentException>(() => first.AddInnerResult(first));
    }

    [Fact]
    public void SuccessCannotContainErrorsOrInventTypedResult()
    {
        Assert.Throws<ArgumentException>(() => new ServiceResult(true, "error"));
        Assert.Throws<InvalidOperationException>(() => ServiceResult.Success().AddValidationError("invalid"));
        Assert.Throws<InvalidOperationException>(() => ServiceResult<string>.FromServiceResult(ServiceResult.Success()));
        Assert.Throws<ArgumentNullException>(() => ServiceResult<string>.Success(null!));
        Assert.Equal(0, ServiceResult<int>.Success(0).Result);
    }

    [Fact]
    public void JsonRoundTripPreservesSuccessFailureAndPagination()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var page = ServiceResult<BonPaginatedResult<string>>.Success(new(["one"], 1, 1, 5))
            .WithCorrelationId("page");
        var decoded = JsonSerializer.Deserialize<ServiceResult<BonPaginatedResult<string>>>(
            JsonSerializer.Serialize(page, options), options)!;
        Assert.True(decoded.IsSuccess);
        Assert.Equal("page", decoded.CorrelationId);
        Assert.Equal(5, decoded.Result.TotalCount);
        Assert.Equal("one", Assert.Single(decoded.Result.Results));
        var error = ServiceResult<string>.Failure("invalid", "BadInput")
            .AddValidationError("required").AddInnerResult(ServiceResult.Failure("child"));
        var decodedError = JsonSerializer.Deserialize<ServiceResult<string>>(JsonSerializer.Serialize(error, options), options)!;
        Assert.True(decodedError.IsFailure);
        Assert.Equal(error.Timestamp, decodedError.Timestamp);
        Assert.Equal("BadInput", decodedError.ErrorCode);
        Assert.Single(decodedError.InnerResults);
        Assert.Single(decodedError.ValidationErrors);
    }

    [Fact]
    public void InputCollectionsAreSnapshottedAndPaginationValidated()
    {
        var errors = new List<string> { "first" };
        var details = new Dictionary<string, string> { ["Name"] = "required" };
        var result = ServiceResult.Failure("invalid", validationErrors: errors, validationDetails: details);
        errors.Clear();
        details.Clear();
        Assert.Single(result.ValidationErrors);
        Assert.Single(result.ValidationDetails);
        var dto = new BonPaginateDto { Skip = -1 };
        Assert.False(Validator.TryValidateObject(dto, new ValidationContext(dto), [], true));
        Assert.Equal(20, new BonPaginateDto().Take);
    }

    [Fact]
    public void ExpectedExceptionsPreserveCauseAndUseCaseClassification()
    {
        var cause = new InvalidOperationException("cause");
        var error = new BonEntityNotFoundException(typeof(string), 1, cause);
        Assert.Equal(BonApplicationErrorKind.NotFound, error.Kind);
        Assert.Same(cause, error.InnerException);
        Assert.Equal("EntityNotFound", error.ErrorCode);
    }
}
