using Bonyan.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bonyan.EntityFrameworkCore;

/// <summary>Configures indexes for durable polling. Apply the resulting migration before starting workers.</summary>
public static class BonMessagingPersistenceModelExtensions
{
    public static ModelBuilder ConfigureBonOutbox(this ModelBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Entity<BonOutboxMessage>().HasIndex(message => new
        {
            message.DeadLetteredAtUtc, message.NextAttemptAtUtc, message.LeaseUntilUtc, message.CreatedAt
        });
        return builder;
    }

    public static ModelBuilder ConfigureBonInbox(this ModelBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Entity<BonInboxMessage>().HasIndex(message => message.ReceivedAtUtc);
        return builder;
    }
    public static ModelBuilder ConfigureBonSaga(this ModelBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Entity<BonSagaInstance>().HasIndex(state => state.UpdatedAtUtc);
        return builder.ConfigureBonOutbox().ConfigureBonInbox();
    }
}
