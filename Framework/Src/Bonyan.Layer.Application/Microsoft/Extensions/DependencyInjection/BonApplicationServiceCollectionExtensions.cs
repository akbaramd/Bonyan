using Bonyan.Layer.Domain.DomainEvent.Abstractions;
using Bonyan.Layer.Domain.Events;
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
