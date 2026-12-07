using Bonyan.Mediators;
using BonyanTemplate.Domain.Books.DomainEvents;
using Microsoft.Extensions.Logging;

namespace BonyanTemplate.Application.Books.Handlers;

/// <summary>Demonstrates handling a domain event in the application layer.</summary>
public sealed class BookBonDomainHandler(ILogger<BookBonDomainHandler> logger) : IBonEventHandler<BookCreated>
{
    public Task HandleAsync(BookCreated @event, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogInformation("Book created.");
        return Task.CompletedTask;
    }
}