using Bonyan.Domain.DomainEvent.Abstractions;
using Bonyan.Domain.Mediator;
using Bonyan.Modularity;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection
{
    public static class BonApplicationServiceCollectionExtensions
    {
        public static BonConfigurationContext AddApplication(this BonConfigurationContext context)
        {
            // Register the in-memory domain event bus by default
            context.Services.TryAddTransient<IBonDomainEventDispatcher, BonDomainEventDispatcher>();

            return context;
        }

       
    }
}
