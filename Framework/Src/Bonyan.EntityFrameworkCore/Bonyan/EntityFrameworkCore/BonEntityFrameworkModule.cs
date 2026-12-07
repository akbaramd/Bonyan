using Bonyan.Domain.Mediator;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Bonyan.MultiTenant;
using Bonyan.UnitOfWork;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.EntityFrameworkCore
{
    public class BonEntityFrameworkModule : BonModule
    {
        public BonEntityFrameworkModule()
        {
            DependOn<BonUnitOfWorkModule>();
            DependOn<BonMultiTenantModule>();
            DependOn<Bonyan.Domain.BonDomainModule>();
            DependOn<BonDomainMediatorModule>();
        }

        public override ValueTask OnConfigureAsync(BonConfigurationContext context , CancellationToken cancellationToken = default)
        {
            context.Services.AddTransient(typeof(IBonDbContextProvider<>), typeof(BonUnitOfWorkBonDbContextProvider<>));
            context.Services.AddTransient<Bonyan.UnitOfWork.IBonUnitOfWorkEventDispatcher, BonDomainEventUnitOfWorkDispatcher>();
            return base.OnConfigureAsync(context);
        }
    }
}
