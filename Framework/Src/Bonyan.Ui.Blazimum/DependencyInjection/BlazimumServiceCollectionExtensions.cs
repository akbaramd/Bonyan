using Bonyan.Ui.Blazimum.Navigation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bonyan.Ui.Blazimum.DependencyInjection;

public static class BlazimumServiceCollectionExtensions
{
    public static IServiceCollection AddBlazimumAdmin(
        this IServiceCollection services,
        Action<BlazimumNavigationOptions>? configure = null)
    {
        if (configure is not null)
        {
            services.Configure(configure);
        }
        else
        {
            services.AddOptions<BlazimumNavigationOptions>();
        }

        services.TryAddScoped<IBlazimumNavigationManager, BlazimumNavigationManager>();
        return services;
    }

    public static IServiceCollection AddBlazimumMenuContributor<TContributor>(this IServiceCollection services)
        where TContributor : class, IBlazimumMenuContributor
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBlazimumMenuContributor, TContributor>());
        return services;
    }
}
