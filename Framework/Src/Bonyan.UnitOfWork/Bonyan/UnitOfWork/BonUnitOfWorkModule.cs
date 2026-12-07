using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bonyan.UnitOfWork;

public class BonUnitOfWorkModule : BonModule
{
    public override ValueTask OnConfigureAsync(BonConfigurationContext context, CancellationToken cancellationToken = default)
    {
        context.Services.AddTransient<BonUnitOfWorkInterceptor>();
        context.Services.AddTransient<IBonUnitOfWork, BonUnitOfWork>();
        context.Services.TryAddSingleton<BonUnitOfWorkManager>();
        context.Services.TryAddSingleton<IBonUnitOfWorkManager>(sp => sp.GetRequiredService<BonUnitOfWorkManager>());
        
        context.Services.TryAddSingleton<IUnitOfWorkTransactionBehaviourProvider, NullUnitOfWorkTransactionBehaviourProvider>();
        context.Services.TryAddTransient<IUnitOfWorkEventPublisher, BonUnitOfWorkEventPublisher>();
        context.Services.AddSingleton<BonAmbientBonUnitOfWork>();
        context.Services.AddSingleton<IBonAmbientBonUnitOfWork>(serviceProvider =>
            serviceProvider.GetRequiredService<BonAmbientBonUnitOfWork>());
        context.Services.AddSingleton<IBonUnitOfWorkAccessor>(serviceProvider =>
            serviceProvider.GetRequiredService<BonAmbientBonUnitOfWork>());
        
        context.Services.OnRegistered(UnitOfWorkInterceptorRegistrar.RegisterIfNeeded);
        return base.OnConfigureAsync(context, cancellationToken);
    }
}
