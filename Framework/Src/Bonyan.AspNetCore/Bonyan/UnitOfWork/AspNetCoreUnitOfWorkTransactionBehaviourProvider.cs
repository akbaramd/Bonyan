using Microsoft.Extensions.Options;

namespace Bonyan.UnitOfWork;

public class AspNetCoreUnitOfWorkTransactionBehaviourProvider : IUnitOfWorkTransactionBehaviourProvider
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly AspNetCoreUnitOfWorkTransactionBehaviourProviderOptions _options;

    public virtual bool? IsTransactional {
        get {
            var httpContext = _httpContextAccessor.HttpContext;
            if (httpContext == null)
            {
                return null;
            }

            if (httpContext.WebSockets.IsWebSocketRequest)
            {
                return null;
            }

            var currentUrl = httpContext.Request.Path.Value;
            if (currentUrl != null)
            {
                foreach (var url in _options.NonTransactionalUrls)
                {
                    if (httpContext.Request.Path.StartsWithSegments(url, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
            }

            return !(HttpMethods.IsGet(httpContext.Request.Method) ||
                     HttpMethods.IsHead(httpContext.Request.Method) ||
                     HttpMethods.IsOptions(httpContext.Request.Method));
        }
    }

    public AspNetCoreUnitOfWorkTransactionBehaviourProvider(
        IHttpContextAccessor httpContextAccessor,
        IOptions<AspNetCoreUnitOfWorkTransactionBehaviourProviderOptions> options)
    {
        _httpContextAccessor = httpContextAccessor;
        _options = options.Value;
    }
}
