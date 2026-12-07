using Bonyan.DependencyInjection;
using Bonyan.DependencyInjection.ServiceProvider;
using Bonyan.Domain.DomainEvent.Abstractions;
using Bonyan.Domain.DomainService;
using Bonyan.MultiTenant;
using Bonyan.UnitOfWork;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bonyan.Domain.Services;

/// <summary>
/// Optional framework-integrated base for domain services. Business dependencies should
/// be constructor-injected; ambient tenancy, logging and event dispatch remain conveniences.
/// </summary>
public abstract class BonDomainService : BonLazyServiceProviderConfigurator, IBonDomainService, IBonUnitOfWorkEnabled
{
    protected ILoggerFactory LoggerFactory =>
        LazyServiceProvider.LazyGetService<ILoggerFactory>() ?? NullLoggerFactory.Instance;

    protected IBonCurrentTenant BonCurrentTenant =>
        LazyServiceProvider.LazyGetRequiredService<IBonCurrentTenant>();

    protected IBonDomainEventDispatcher? DomainEventDispatcher =>
        LazyServiceProvider.LazyGetService<IBonDomainEventDispatcher>();

    protected ILogger Logger => LazyServiceProvider.LazyGetService<ILogger>(
        _ => LoggerFactory.CreateLogger(GetType().FullName ?? GetType().Name));
}
