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
    IBonAmbientBonUnitOfWork ambient) : IOutboxDeliveryStore where TDbContext : IBonOutBoxDbContext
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
        var messages = await context.OutboxMessages.AsNoTracking().Where(message => message.DeadLetteredAtUtc == null)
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
        await context.OutboxMessages.Where(message => message.Id == id && message.LeaseId == null).ExecuteDeleteAsync(cancellationToken);
        await owner.CompleteAsync(cancellationToken);
    }

    public async Task<BonOutboxMessage?> ClaimAsync(DateTime now, TimeSpan leaseDuration, int maxAttempts, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxAttempts);
        if (leaseDuration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(leaseDuration));

        // No read transaction spans the compare-and-set. Each UPDATE is atomic on the database.
        await using var owner = manager.Begin(requiresNew: true);
        var context = await GetContextAsync(owner, cancellationToken);
        var available = context.OutboxMessages.Where(m => m.DeadLetteredAtUtc == null &&
            (m.LeaseUntilUtc == null || m.LeaseUntilUtc <= now) &&
            (m.NextAttemptAtUtc == null || m.NextAttemptAtUtc <= now));

        await available.Where(m => m.Attempts >= maxAttempts).ExecuteUpdateAsync(setters => setters
            .SetProperty(m => m.DeadLetteredAtUtc, now)
            .SetProperty(m => m.LeaseId, (Guid?)null)
            .SetProperty(m => m.LeaseUntilUtc, (DateTime?)null)
            .SetProperty(m => m.LastError, "Delivery attempts exhausted; previous delivery outcome may be unknown."),
            cancellationToken);

        var candidates = await available.Where(m => m.Attempts < maxAttempts)
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).Select(m => m.Id).Take(32).ToListAsync(cancellationToken);
        var leaseId = Guid.NewGuid();
        var until = now + leaseDuration;
        foreach (var id in candidates)
        {
            var changed = await available.Where(m => m.Id == id && m.Attempts < maxAttempts)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(m => m.LeaseId, leaseId)
                    .SetProperty(m => m.LeaseUntilUtc, until)
                    .SetProperty(m => m.Attempts, m => m.Attempts + 1), cancellationToken);
            if (changed != 1) continue;
            var claimed = await context.OutboxMessages.AsNoTracking()
                .SingleOrDefaultAsync(m => m.Id == id && m.LeaseId == leaseId, cancellationToken);
            await owner.CompleteAsync(cancellationToken);
            return claimed;
        }
        await owner.CompleteAsync(cancellationToken);
        return null;
    }

    public Task<bool> RenewAsync(Guid id, Guid leaseId, DateTime now, TimeSpan leaseDuration, CancellationToken cancellationToken = default)
    {
        if (leaseDuration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(leaseDuration));
        return WithContextAsync(async (context, token) => await Owned(context, id, leaseId, now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.LeaseUntilUtc, now + leaseDuration), token) == 1, cancellationToken);
    }

    public Task<bool> AcknowledgeAsync(Guid id, Guid leaseId, DateTime now, CancellationToken cancellationToken = default)
        => WithContextAsync(async (context, token) => await Owned(context, id, leaseId, now).ExecuteDeleteAsync(token) == 1, cancellationToken);

    public Task<bool> FailAsync(Guid id, Guid leaseId, DateTime now, DateTime? nextAttempt, string error, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(error);
        var detail = error[..Math.Min(error.Length, 1024)];
        DateTime? deadLettered = nextAttempt is null ? now : null;
        return WithContextAsync(async (context, token) => await Owned(context, id, leaseId, now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(m => m.LeaseId, (Guid?)null)
                .SetProperty(m => m.LeaseUntilUtc, (DateTime?)null)
                .SetProperty(m => m.NextAttemptAtUtc, nextAttempt)
                .SetProperty(m => m.LastError, detail)
                .SetProperty(m => m.DeadLetteredAtUtc, deadLettered), token) == 1, cancellationToken);
    }

    public Task<IReadOnlyList<BonOutboxMessage>> GetDeadLettersAsync(int limit = 100, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        return WithContextAsync<IReadOnlyList<BonOutboxMessage>>(async (context, token) =>
            await context.OutboxMessages.AsNoTracking().Where(m => m.DeadLetteredAtUtc != null)
                .OrderBy(m => m.DeadLetteredAtUtc).ThenBy(m => m.Id).Take(limit).ToListAsync(token), cancellationToken);
    }

    public Task<bool> RequeueAsync(Guid id, CancellationToken cancellationToken = default)
        => WithContextAsync(async (context, token) => await context.OutboxMessages
            .Where(m => m.Id == id && m.DeadLetteredAtUtc != null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(m => m.Attempts, 0)
                .SetProperty(m => m.LeaseId, (Guid?)null)
                .SetProperty(m => m.LeaseUntilUtc, (DateTime?)null)
                .SetProperty(m => m.NextAttemptAtUtc, (DateTime?)null)
                .SetProperty(m => m.DeadLetteredAtUtc, (DateTime?)null)
                .SetProperty(m => m.LastError, (string?)null), token) == 1, cancellationToken);

    private static IQueryable<BonOutboxMessage> Owned(TDbContext context, Guid id, Guid leaseId, DateTime now)
        => context.OutboxMessages.Where(m => m.Id == id && m.LeaseId == leaseId &&
            m.LeaseUntilUtc > now && m.DeadLetteredAtUtc == null);

    private async Task<TResult> WithContextAsync<TResult>(Func<TDbContext, CancellationToken, Task<TResult>> action, CancellationToken token)
    {
        await using var owner = manager.Begin(requiresNew: true);
        var context = await GetContextAsync(owner, token);
        var result = await action(context, token);
        await owner.CompleteAsync(token);
        return result;
    }

    private static Task<TDbContext> GetContextAsync(IBonUnitOfWork owner, CancellationToken token) =>
        owner.ServiceProvider.GetRequiredService<IBonDbContextProvider<TDbContext>>().GetDbContextAsync(token);
}
