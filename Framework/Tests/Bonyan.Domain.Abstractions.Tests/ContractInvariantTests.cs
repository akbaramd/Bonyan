using Bonyan.Domain.DomainService;
using Bonyan.Domain.Exceptions;
using Bonyan.Domain.Repository.Abstractions;
using Bonyan.Domain.Specification.Abstractions;

namespace Bonyan.Domain.Abstractions.Tests;

public sealed class ContractInvariantTests
{
    [Fact]
    public void DomainFailureNeverExposesADefaultValueAsSuccess()
    {
        var failed = BonDomainResult<int>.Failure("Insufficient funds.", "Balance");
        Assert.True(failed.IsFailure);
        Assert.False(failed.TryGetValue(out _));
        var exception = Assert.Throws<BonDomainException>(() => failed.Value);
        Assert.Equal("Balance", exception.ErrorCode);
        Assert.Equal("Insufficient funds.", exception.Message);
        var success = BonDomainResult<int>.Success(0);
        Assert.True(success.TryGetValue(out var value));
        Assert.Equal(0, value);
        Assert.Null(success.ErrorMessage);
        Assert.Null(success.ErrorCode);
        Assert.Throws<ArgumentException>(() => BonDomainResult.Failure(" "));
        Assert.Throws<ArgumentException>(() => BonDomainResult.Failure("Invalid", ""));
    }

    [Fact]
    public void DomainExceptionRetainsItsCauseAndBusinessCode()
    {
        var cause = new InvalidOperationException("cause");
        var exception = new BonDomainException("Invalid transition", "Transition", 17, cause);
        Assert.Equal("Transition", exception.ErrorCode);
        Assert.Equal(17, exception.Parameters);
        Assert.Same(cause, exception.InnerException);
    }

    [Fact]
    public void PaginationOwnsAStableSnapshotAndValidatesInput()
    {
        var source = new List<int> { 1, 2 };
        var page = new BonPaginatedResult<int>(source, 2, 2, 5);
        source.Clear();
        Assert.Equal(new[] { 1, 2 }, page.Results);
        Assert.Equal(2, page.Page);
        Assert.Equal(3, page.TotalPages);
        Assert.Equal(0, new BonPaginatedResult<int>([], 0, 0, 5).TotalPages);
        Assert.Throws<ArgumentOutOfRangeException>(() => new BonPaginatedResult<int>([], -1, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BonPaginatedResult<int>([], 0, -1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BonPaginatedResult<int>([], 0, 1, -1));
    }

    [Fact]
    public void SortSpecificationRejectsExpressionInjectionAndInvalidPagination()
    {
        Assert.Equal("desc", new Sorted(0, 5, "Name", "DESC").SortDirection);
        Assert.Equal("asc", new Sorted(0, 5, "Name", null).SortDirection);
        Assert.Throws<ArgumentException>(() => new Sorted(0, 5, "Name desc, Id", "asc"));
        Assert.Throws<ArgumentException>(() => new Sorted(0, 5, "Name", "random"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Sorted(-1, 5, "Name", "asc"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Sorted(0, 5, "Name", "asc") { Take = -1 });
    }

    private sealed class Sorted(int skip, int take, string property, string? direction)
        : BonPaginatedAndSortableSpecification<object>(skip, take, property, direction)
    {
        public override void Handle(IBonSpecificationContext<object> context) { }
    }
}
