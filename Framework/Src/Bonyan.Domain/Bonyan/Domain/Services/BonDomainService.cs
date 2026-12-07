using Bonyan.DependencyInjection;
using Bonyan.DependencyInjection.ServiceProvider;
using Bonyan.Domain.DomainEvent.Abstractions;
using Bonyan.Domain.DomainService;
using Bonyan.MultiTenant;
using Bonyan.UnitOfWork;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bonyan.Domain.Services;

public abstract class BonDomainService : BonLazyServiceProviderConfigurator, IBonDomainService ,IBonUnitOfWorkEnabled
{
    
    
    protected ILoggerFactory LoggerFactory => LazyServiceProvider.LazyGetRequiredService<ILoggerFactory>();
    protected IBonCurrentTenant BonCurrentTenant => LazyServiceProvider.LazyGetRequiredService<IBonCurrentTenant>();
    protected IBonDomainEventDispatcher? DomainEventDispatcher => LazyServiceProvider.LazyGetService<IBonDomainEventDispatcher>();
    protected ILogger Logger => LazyServiceProvider.LazyGetService<ILogger>(provider => LoggerFactory?.CreateLogger(GetType().FullName!) ?? NullLogger.Instance); }
