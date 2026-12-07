namespace Bonyan.DependencyInjection.Interception;

public abstract class BonInterceptor : IBonInterceptor
{
    public abstract Task InterceptAsync(IBonMethodInvocation invocation);
}