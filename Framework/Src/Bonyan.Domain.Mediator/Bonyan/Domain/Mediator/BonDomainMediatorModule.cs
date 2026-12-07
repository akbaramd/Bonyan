using Bonyan.Domain.DomainEvent.Abstractions;
using Bonyan.Mediators;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bonyan.Domain.Mediator;

/// <summary>Registers the default in-process domain-event transport.</summary>
[DependsOn(typeof(BonMediatorModule))]
public class BonDomainMediatorModule : BonModule
{
    public override ValueTask OnConfigureAsync(BonConfigurationContext context, CancellationToken cancellationToken = default)
    {
        context.Services.TryAddTransient<IBonDomainEventDispatcher, BonDomainEventDispatcher>();
        return base.OnConfigureAsync(context, cancellationToken);
    }
}
