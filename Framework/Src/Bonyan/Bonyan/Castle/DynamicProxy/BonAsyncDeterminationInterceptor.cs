using System.Collections.Concurrent;
using System.Reflection;
using Bonyan.DependencyInjection.Interception;
using Castle.DynamicProxy;

namespace Bonyan.Castle.DynamicProxy;

/// <summary>
/// Routes synchronous, Task and ValueTask methods through a Bonyan interceptor.
/// ValueTask completion is observed before the interceptor's post-invocation logic runs.
/// </summary>
public class BonAsyncDeterminationInterceptor<TInterceptor> : AsyncDeterminationInterceptor, IInterceptor
    where TInterceptor : IBonInterceptor
{
    private static readonly ConcurrentDictionary<Type, Action<BonAsyncDeterminationInterceptor<TInterceptor>, IInvocation>>
        ValueTaskHandlers = new();
    private readonly TInterceptor _interceptor;

    public BonAsyncDeterminationInterceptor(TInterceptor interceptor)
        : base(new BonCastleAsyncInterceptorAdapter<TInterceptor>(interceptor))
    {
        _interceptor = interceptor;
    }

    public new void Intercept(IInvocation invocation)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        var returnType = invocation.GetConcreteMethod().ReturnType;
        if (returnType == typeof(ValueTask))
        {
            invocation.ReturnValue = new ValueTask(InterceptValueTaskAsync(invocation, invocation.CaptureProceedInfo()));
            return;
        }

        if (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(ValueTask<>))
        {
            var handler = ValueTaskHandlers.GetOrAdd(returnType.GetGenericArguments()[0], static type =>
                typeof(BonAsyncDeterminationInterceptor<TInterceptor>)
                    .GetMethod(nameof(InterceptGenericValueTask), BindingFlags.Static | BindingFlags.NonPublic)!
                    .MakeGenericMethod(type)
                    .CreateDelegate<Action<BonAsyncDeterminationInterceptor<TInterceptor>, IInvocation>>());
            handler(this, invocation);
            return;
        }

        if (typeof(Task).IsAssignableFrom(returnType))
        {
            base.Intercept(invocation);
            return;
        }

        // Synchronous signatures need an explicit result transfer.
        var adapter = new BonCastleMethodInvocationAdapter(invocation, invocation.CaptureProceedInfo(),
            static (call, proceed) =>
            {
                proceed.Invoke();
                return Task.CompletedTask;
            });
        Nito.AsyncEx.AsyncContext.Run(() => _interceptor.InterceptAsync(adapter));

        if (returnType != typeof(void))
            invocation.ReturnValue = adapter.ReturnValue;
    }

    private async Task InterceptValueTaskAsync(IInvocation invocation, IInvocationProceedInfo proceedInfo)
    {
        var adapter = new BonCastleMethodInvocationAdapter(invocation, proceedInfo, static async (call, proceed) =>
        {
            proceed.Invoke();
            await ((ValueTask)call.ReturnValue).ConfigureAwait(false);
        });
        await _interceptor.InterceptAsync(adapter).ConfigureAwait(false);
    }

    private static void InterceptGenericValueTask<TResult>(
        BonAsyncDeterminationInterceptor<TInterceptor> interceptor, IInvocation invocation)
    {
        invocation.ReturnValue = new ValueTask<TResult>(
            interceptor.InterceptValueTaskAsync<TResult>(invocation, invocation.CaptureProceedInfo()));
    }

    private async Task<TResult> InterceptValueTaskAsync<TResult>(
        IInvocation invocation, IInvocationProceedInfo proceedInfo)
    {
        var adapter = new BonCastleMethodInvocationAdapterWithReturnValue<TResult>(
            invocation, proceedInfo, static async (call, proceed) =>
            {
                proceed.Invoke();
                return await ((ValueTask<TResult>)call.ReturnValue).ConfigureAwait(false);
            });
        await _interceptor.InterceptAsync(adapter).ConfigureAwait(false);
        return (TResult)adapter.ReturnValue!;
    }
}
