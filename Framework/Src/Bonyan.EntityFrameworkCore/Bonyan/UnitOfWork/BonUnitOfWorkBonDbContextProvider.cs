using Bonyan.EntityFrameworkCore;
using Bonyan.UnitOfWork.Exceptions;
using Bonyan.MultiTenant;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bonyan.UnitOfWork;

/// <summary>Creates one EF context per requested context type inside the owning unit-of-work scope.</summary>
public class BonUnitOfWorkBonDbContextProvider<TDbContext> : IBonDbContextProvider<TDbContext>
    where TDbContext : IEfDbContext
{
    private const string TransactionRegistryKey = "Bonyan.EntityFrameworkCore.EnlistedTransactions";
    public ILogger<BonUnitOfWorkBonDbContextProvider<TDbContext>> Logger { get; set; }
        = NullLogger<BonUnitOfWorkBonDbContextProvider<TDbContext>>.Instance;

    protected readonly IBonUnitOfWorkManager BonUnitOfWorkManager;
    protected readonly IBonCurrentTenant BonCurrentTenant;

    public BonUnitOfWorkBonDbContextProvider(IBonUnitOfWorkManager bonUnitOfWorkManager, IBonCurrentTenant bonCurrentTenant)
    {
        BonUnitOfWorkManager = bonUnitOfWorkManager ?? throw new ArgumentNullException(nameof(bonUnitOfWorkManager));
        BonCurrentTenant = bonCurrentTenant ?? throw new ArgumentNullException(nameof(bonCurrentTenant));
    }

    public virtual Task<TDbContext> GetDbContextAsync() => GetDbContextAsync(CancellationToken.None);

    public virtual async Task<TDbContext> GetDbContextAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var uow = BonUnitOfWorkManager.Current
            ?? throw new BonUnitOfWorkNotFoundException("A BonDbContext can only be created inside an active unit of work.");

        var tenantId = BonCurrentTenant.Id;
        EfCoreUnitOfWorkTenantGuard.BindOrValidate(uow, tenantId);
        var contextType = uow.ServiceProvider.GetServices<BonDbContextTypeMapping>()
            .LastOrDefault(mapping => mapping.Alias == typeof(TDbContext))?.ContextType ?? typeof(TDbContext);
        var key = contextType.AssemblyQualifiedName!;
        var api = (EfCoreBonDatabaseApi)await uow.GetOrAddDatabaseApiAsync(key,
            async token => new EfCoreBonDatabaseApi(await CreateDbContextAsync(uow, token), tenantId),
            cancellationToken);

        // A tracked context cannot safely change its tenant filter or database binding.
        if (api.TenantId != tenantId)
        {
            var failure = new InvalidOperationException("The tenant changed inside an existing unit of work. Open a requires-new scope.");
            uow.MarkRollbackOnly(failure);
            throw failure;
        }

        return (TDbContext)api.DbContext;
    }

    protected virtual Task<TDbContext> CreateDbContextAsync(IBonUnitOfWork uow, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return uow.Options.IsTransactional
            ? CreateDbContextWithTransactionAsync(uow, cancellationToken)
            : Task.FromResult(uow.ServiceProvider.GetRequiredService<TDbContext>());
    }

    protected virtual async Task<TDbContext> CreateDbContextWithTransactionAsync(
        IBonUnitOfWork uow, CancellationToken cancellationToken)
    {
        var context = uow.ServiceProvider.GetRequiredService<TDbContext>();
        var options = uow.Options;
        if (context.Database.ProviderName == "Microsoft.EntityFrameworkCore.InMemory")
            throw new NotSupportedException("The EF Core InMemory provider does not support transactions.");
        var registry = uow.GetOrAddItem(TransactionRegistryKey, _ => new List<EfCoreBonTransactionApi>());
        if (context.Database.IsRelational())
        {
            var connection = context.Database.GetDbConnection();
            if (options.Timeout is { } milliseconds)
                context.Database.SetCommandTimeout(TimeSpan.FromSeconds(Math.Max(1, Math.Ceiling(milliseconds / 1000d))));

            var existing = registry.FirstOrDefault(api => api.StarterDbContext.Database.IsRelational() &&
                ReferenceEquals(api.StarterDbContext.Database.GetDbConnection(), connection));
            if (existing is not null)
            {
                await context.Database.UseTransactionAsync(existing.DbContextTransaction.GetDbTransaction(), cancellationToken);
                return context;
            }
        }

        // Never downgrade an explicitly requested transaction to nontransactional execution.
        if (registry.Count > 0 && !options.AllowMultipleTransactions)
            throw new InvalidOperationException("This context requires an independent transaction. Use a shared physical connection, a requires-new scope, or explicitly opt in to non-atomic multiple transactions.");

        var transaction = options.IsolationLevel is { } isolation
            ? await context.Database.BeginTransactionAsync(isolation, cancellationToken)
            : await context.Database.BeginTransactionAsync(cancellationToken);

        var api = new EfCoreBonTransactionApi(transaction, context);
        try
        {
            uow.AddTransactionApi($"EF:{typeof(TDbContext).AssemblyQualifiedName}", api);
            registry.Add(api);
        }
        catch (Exception failure)
        {
            try { await transaction.DisposeAsync(); }
            catch (Exception cleanup) { failure.Data["Bonyan.UnitOfWork.TransactionDisposalError"] = cleanup; }
            throw;
        }

        return context;
    }
}
