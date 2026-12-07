using Bonyan;
using Bonyan.Castle.DynamicProxy;
using Bonyan.DependencyInjection;
using Bonyan.DependencyInjection.ServiceProvider;
using Bonyan.Modularity;
using Bonyan.Tracing;

namespace Microsoft.Extensions.DependencyInjection
{
    public static class BonServiceCollectionExtensions
    {
        public static IServiceCollection AddBonyan(
            
            this IServiceCollection services, string serviceKey,Action<BonConfigurationContext> configure)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configure);
            ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey, nameof(serviceKey));
            
            services.AddTransient(typeof(BonAsyncDeterminationInterceptor<>));
            services.AddTransient<IBonCachedServiceProviderBase, BonLazyServiceProvider>();
            services.AddTransient<IBonLazyServiceProvider, BonLazyServiceProvider>();
            services.AddSingleton<ICorrelationIdProvider, DefaultCorrelationIdProvider>();
            services.AddOptions();
            services.AddLogging();
            services.AddLocalization();
            
            // Register before creating the configuration provider so every phase
            // can resolve the same service manager.
            var manager = new BonServiceManager { ServiceId = serviceKey };
            var registration = ServiceDescriptor.Singleton(manager);
            services.Add(registration);
            using var context = new BonConfigurationContext(services) { ServiceManager = manager };
            configure(context);

            // Preserve the existing callback contract for explicitly replaced managers.
            if (!ReferenceEquals(context.ServiceManager, manager))
            {
                services.Remove(registration);
                services.AddSingleton(context.ServiceManager
                    ?? throw new InvalidOperationException("A service manager is required."));
            }
            
            return services;
        }
    }
}
