using Bonyan.ObjectMapping;
using Bonyan.Validation;
using Bonyan.DependencyInjection;
using Bonyan.DependencyInjection.ServiceProvider;
using Bonyan.Mediators;
using Bonyan.MultiTenant;
using Bonyan.UnitOfWork;
using Bonyan.User;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bonyan.Application.Services;

/// <summary>Optional server-side base for application use cases; prefer constructor injection for business dependencies.</summary>
public abstract class BonApplicationService :  BonLazyServiceProviderConfigurator, IBonApplicationService, IBonUnitOfWorkEnabled, IBonValidationEnabled
{
    public IBonCurrentUser BonCurrentUser => LazyServiceProvider.LazyGetRequiredService<IBonCurrentUser>();
    public IBonCurrentTenant BonCurrentTenant => LazyServiceProvider.LazyGetRequiredService<IBonCurrentTenant>();
    public IBonObjectMapper Mapper => LazyServiceProvider.LazyGetRequiredService<IBonObjectMapper>();
    public IBonMediator BonMessageBus => LazyServiceProvider.LazyGetRequiredService<IBonMediator>();

    protected IBonUnitOfWorkManager UnitOfWorkManager =>
        LazyServiceProvider.LazyGetRequiredService<IBonUnitOfWorkManager>();

    protected ILoggerFactory LoggerFactory => LazyServiceProvider.LazyGetService<ILoggerFactory>() ?? NullLoggerFactory.Instance;

    protected ILogger Logger => LazyServiceProvider.LazyGetService<ILogger>(provider =>
        LoggerFactory?.CreateLogger(GetType().FullName!) ?? NullLogger.Instance);

    protected IBonUnitOfWork? CurrentUnitOfWork => UnitOfWorkManager.Current;
}
