using Bonyan.DependencyInjection;
using Bonyan.DependencyInjection.Interception;
using Bonyan.Operations;
using Microsoft.Extensions.Options;

namespace Bonyan.UnitOfWork;

/// <summary>Joins or creates the unit of work, propagates cancellation and prevents commit on failure.</summary>
public class BonUnitOfWorkInterceptor(
    IBonUnitOfWorkManager unitOfWorkManager,
    IOptions<BonUnitOfWorkDefaultOptions> defaultOptions,
    IUnitOfWorkTransactionBehaviourProvider transactionBehaviourProvider) : BonInterceptor
{
    public override async Task InterceptAsync(IBonMethodInvocation invocation)
    {
        if (!BonUnitOfWorkHelper.IsUnitOfWorkMethod(invocation.Method, invocation.TargetObject.GetType(), out var attribute))
        {
            await invocation.ProceedAsync();
            return;
        }

        var options = CreateOptions(invocation, attribute);
        // A reservation is owned by middleware. Begin returns a participation handle.
        var requiresNew = attribute?.RequiresNew == true;
        if (!requiresNew) unitOfWorkManager.TryBeginReserved(BonUnitOfWork.UnitOfWorkReservationName, options);
        await using var uow = unitOfWorkManager.Begin(options, requiresNew);
        var parameters = invocation.Method.GetParameters();
        var tokenIndex = Array.FindIndex(parameters, parameter => parameter.ParameterType == typeof(CancellationToken));
        var originalToken = tokenIndex >= 0 && invocation.Arguments[tokenIndex] is CancellationToken token ? token : CancellationToken.None;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(originalToken, uow.TimeoutToken);
        if (tokenIndex >= 0) invocation.Arguments[tokenIndex] = linked.Token;
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            await invocation.ProceedAsync();
            linked.Token.ThrowIfCancellationRequested();
            if (invocation.ReturnValue is IBonOperationResult { IsSuccess: false })
            {
                await uow.RollbackAsync(CancellationToken.None);
                return;
            }

            await uow.CompleteAsync(linked.Token);
        }
        catch (Exception failure)
        {
            if (!uow.IsCompleted)
            {
                uow.MarkRollbackOnly(failure);
                try { await uow.RollbackAsync(CancellationToken.None); }
                catch (Exception cleanup) { failure.Data["Bonyan.UnitOfWork.RollbackError"] = cleanup; }
            }
            throw;
        }
        finally
        {
            if (tokenIndex >= 0) invocation.Arguments[tokenIndex] = originalToken;
        }
    }

    private BonUnitOfWorkOptions CreateOptions(IBonMethodInvocation invocation, BonUnitOfWorkAttribute? attribute)
    {
        var options = new BonUnitOfWorkOptions();
        attribute?.SetOptions(options);
        if (attribute?.IsTransactional is null)
        {
            var name = invocation.Method.Name;
            var read = name.StartsWith("Get", StringComparison.OrdinalIgnoreCase) ||
                       name.StartsWith("Find", StringComparison.OrdinalIgnoreCase) ||
                       name.StartsWith("Count", StringComparison.OrdinalIgnoreCase) ||
                       name.StartsWith("Exists", StringComparison.OrdinalIgnoreCase) ||
                       name.StartsWith("Detail", StringComparison.OrdinalIgnoreCase) ||
                       name.StartsWith("Paginated", StringComparison.OrdinalIgnoreCase);
            options.IsTransactional = attribute?.RequiresNew != true && unitOfWorkManager.Current is { } current
                ? current.Options.IsTransactional
                : defaultOptions.Value.CalculateIsTransactional(
                transactionBehaviourProvider.IsTransactional ?? !read);
        }
        return options;
    }
}
