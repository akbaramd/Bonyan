using Bonyan.EntityFrameworkCore;
using Bonyan.Messaging.Abstractions;
using Bonyan.UnitOfWork;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.Messaging.OutBox;

/// <summary>Inserts the unique receipt before handling, and commits it with all enlisted business writes.</summary>
public sealed class EfCoreMessageInbox<TDbContext>(IBonUnitOfWorkManager manager, TimeProvider clock)
    : IBonMessageInbox where TDbContext : IBonInboxDbContext
{
    public async Task<bool> ExecuteAsync(string consumerKey, Guid messageId,
        Func<IServiceProvider, CancellationToken, Task> handler, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(handler);
        var receipt = new BonInboxMessage(consumerKey, messageId, clock.GetUtcNow().UtcDateTime);
        DbUpdateException? insertFailure = null;

        await using (var owner = manager.Begin(requiresNew: true, isTransactional: true))
        {
            if (owner.Options.AllowMultipleTransactions || !owner.Options.IsTransactional)
                throw new InvalidOperationException("The inbox requires one physical transaction.");
            var context = await GetContextAsync(owner, cancellationToken);
            if (await ExistsAsync(context, consumerKey, messageId, cancellationToken))
            {
                await owner.CompleteAsync(cancellationToken);
                return false;
            }

            context.InboxMessages.Add(receipt);
            try { await owner.SaveChangesAsync(cancellationToken); }
            catch (DbUpdateException failure) { insertFailure = failure; }

            if (insertFailure is null)
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, owner.TimeoutToken);
                await handler(owner.ServiceProvider, linked.Token);
                await owner.CompleteAsync(cancellationToken);
                return true;
            }

            // A concurrent insert can lose the uniqueness race. End this transaction first.
            await owner.RollbackAsync(CancellationToken.None);
        }

        // Do not mistake unrelated persistence errors for duplicate delivery.
        await using var verification = manager.Begin(requiresNew: true);
        var verificationContext = await GetContextAsync(verification, cancellationToken);
        var exists = await ExistsAsync(verificationContext, consumerKey, messageId, cancellationToken);
        await verification.CompleteAsync(cancellationToken);
        if (exists) return false;
        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(insertFailure).Throw();
        return false;
    }

    private static Task<TDbContext> GetContextAsync(IBonUnitOfWork owner, CancellationToken token) =>
        owner.ServiceProvider.GetRequiredService<IBonDbContextProvider<TDbContext>>().GetDbContextAsync(token);

    private static Task<bool> ExistsAsync(TDbContext context, string consumerKey, Guid messageId, CancellationToken token)
        => context.InboxMessages.AnyAsync(receipt => receipt.ConsumerKey == consumerKey && receipt.MessageId == messageId, token);
}
