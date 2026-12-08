using Bonyan.Domain;
using Bonyan.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Bonyan.Messaging.Outbox.Tests;

public sealed class DurableMessagingMigrationTests
{
    [Fact]
    public async Task UpgradeRetainsExistingOutboxRowsAndCreatesInboxAndDeliverySchema()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var legacy = new LegacyContext(new DbContextOptionsBuilder<LegacyContext>().UseSqlite(connection).Options);
        await legacy.Database.EnsureCreatedAsync();
        var original = BonOutboxMessage.Create("destination", "original-payload", "contract", "{}", null, "original-correlation");
        legacy.OutboxMessages.Add(original);
        await legacy.SaveChangesAsync();

        await using var current = new CurrentContext(new DbContextOptionsBuilder<CurrentContext>().UseSqlite(connection).Options);
        var source = legacy.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var target = current.GetService<IDesignTimeModel>().Model;
        var operations = current.GetService<IMigrationsModelDiffer>().GetDifferences(source, target.GetRelationalModel());
        Assert.DoesNotContain(operations, op => op is DropTableOperation or DropColumnOperation);
        var added = operations.OfType<AddColumnOperation>().Where(op => op.Table == "OutboxMessages").ToArray();
        Assert.Equal(6, added.Length);
        Assert.Contains(added, op => op.Name == nameof(BonOutboxMessage.Attempts) && !op.IsNullable);
        Assert.Contains(operations, op => op is CreateTableOperation { Name: "InboxMessages" });

        foreach (var command in current.GetService<IMigrationsSqlGenerator>().Generate(operations, target))
            await current.Database.ExecuteSqlRawAsync(command.CommandText);

        var upgraded = await current.OutboxMessages.SingleAsync();
        Assert.Equal(original.Id, upgraded.Id);
        Assert.Equal("original-payload", upgraded.Payload);
        Assert.Equal("original-correlation", upgraded.CorrelationId);
        Assert.Equal(0, upgraded.Attempts);
        Assert.Null(upgraded.LeaseId);
        Assert.Null(upgraded.DeadLetteredAtUtc);

        current.InboxMessages.Add(new BonInboxMessage("consumer", original.Id, DateTime.UtcNow));
        await current.SaveChangesAsync();
        current.ChangeTracker.Clear();
        current.InboxMessages.Add(new BonInboxMessage("consumer", original.Id, DateTime.UtcNow));
        await Assert.ThrowsAsync<DbUpdateException>(() => current.SaveChangesAsync());
        current.ChangeTracker.Clear();
        Assert.Equal(1, await current.InboxMessages.CountAsync());
        Assert.Equal(1, await current.OutboxMessages.CountAsync());
    }

    private sealed class LegacyContext(DbContextOptions<LegacyContext> options) : BonDbContext<LegacyContext>(options)
    {
        public DbSet<BonOutboxMessage> OutboxMessages => Set<BonOutboxMessage>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            var entity = builder.Entity<BonOutboxMessage>();
            entity.Ignore(m => m.Attempts);
            entity.Ignore(m => m.NextAttemptAtUtc);
            entity.Ignore(m => m.LeaseId);
            entity.Ignore(m => m.LeaseUntilUtc);
            entity.Ignore(m => m.DeadLetteredAtUtc);
            entity.Ignore(m => m.LastError);
        }
    }

    private sealed class CurrentContext(DbContextOptions<CurrentContext> options) : BonDbContext<CurrentContext>(options)
    {
        public DbSet<BonOutboxMessage> OutboxMessages => Set<BonOutboxMessage>();
        public DbSet<BonInboxMessage> InboxMessages => Set<BonInboxMessage>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.ConfigureBonOutbox().ConfigureBonInbox();
        }
    }
}
