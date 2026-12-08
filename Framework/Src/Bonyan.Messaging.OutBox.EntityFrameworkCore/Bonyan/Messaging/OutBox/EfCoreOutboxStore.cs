using Bonyan.Domain;
using Bonyan.EntityFrameworkCore;
using Bonyan.UnitOfWork;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.Messaging.OutBox;

/// <summary>
/// Enlists outbox records in the caller's transaction. Polling and deletion use short,
/// independent scopes; this singleton never retains a DbContext.
/// </summary>
public class EfCoreOutboxStore<TDbContext>(
    IBonUnitOfWorkManager manager,
    IBonAmbientBonUnitOfWork ambient) : IOutboxStore where TDbContext : IBonOutBoxDbContext
{
    public async Task AddAsync(BonOutboxMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();

        if (manager.Current is { } current)
        {
            await StageAsync(current, message, cancellationToken);
            return;
        }

        // Do not silently detach writes from a failed or already committed owner.
        if (ambient.UnitOfWork is { IsReserved: false })
            throw new InvalidOperationException("The ambient unit of work cannot accept outbox records.");

        await using var owner = manager.Begin(isTransactional: true);
        await StageAsync(owner, message, cancellationToken);
        await owner.CompleteAsync(cancellationToken);
    }

    private static async Task StageAsync(IBonUnitOfWork owner, BonOutboxMessage message, CancellationToken token)
    {
        try
        {
            if (!owner.Options.IsTransactional || owner.Options.AllowMultipleTransactions)
                throw new InvalidOperationException("The durable outbox requires a single transactional unit of work.");

            var context = await GetContextAsync(owner, token);
            if (context.Database.CurrentTransaction is null)
                throw new InvalidOperationException("The outbox context is not enlisted in a transaction.");

            await context.OutboxMessages.AddAsync(message, token);
            // The owning unit of work flushes business data and outbox together.
        }
        catch (Exception failure)
        {
            owner.MarkRollbackOnly(failure);
            throw;
        }
    }

    public async Task<IEnumerable<BonOutboxMessage>> GetPendingMessagesAsync(CancellationToken cancellationToken = default)
    {
        await using var owner = manager.Begin(requiresNew: true);
        var context = await GetContextAsync(owner, cancellationToken);
        var messages = await context.OutboxMessages.AsNoTracking()
            .OrderBy(message => message.CreatedAt).ThenBy(message => message.Id)
            .Take(100).ToListAsync(cancellationToken);
        await owner.CompleteAsync(cancellationToken);
        return messages;
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var owner = manager.Begin(requiresNew: true, isTransactional: true);
        var context = await GetContextAsync(owner, cancellationToken);
        // Idempotent acknowledgement: another processor may have already deleted the row.
        await context.OutboxMessages.Where(message => message.Id == id).ExecuteDeleteAsync(cancellationToken);
        await owner.CompleteAsync(cancellationToken);
    }

    private static Task<TDbContext> GetContextAsync(IBonUnitOfWork owner, CancellationToken token) =>
        owner.ServiceProvider.GetRequiredService<IBonDbContextProvider<TDbContext>>().GetDbContextAsync(token);
}
