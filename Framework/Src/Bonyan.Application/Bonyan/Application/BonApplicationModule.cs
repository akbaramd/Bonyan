using Bonyan.AutoMapper;
using Bonyan.Mediators;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Bonyan.UnitOfWork;
using Bonyan.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.Application
{
    public class BonApplicationModule : BonModule
    {
        public BonApplicationModule()
        {
            DependOn(typeof(BonAutoMapperModule),
                typeof(BonUnitOfWorkModule),
                typeof(BonMediatorModule),
                typeof(BonValidationModule));
        }


        public override ValueTask OnConfigureAsync(BonConfigurationContext context, CancellationToken cancellationToken = default)
        {
            
            return base.OnConfigureAsync(context, cancellationToken);
        }
    }
}
