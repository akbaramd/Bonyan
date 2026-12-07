using Bonyan.Ui.Blazimum.Feedback;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bonyan.Ui.Blazimum.Shell;

public static class BlazimumUiServiceCollectionExtensions
{
    public static IServiceCollection AddBlazimumUiModule<TModule>(this IServiceCollection services)
        where TModule : class, IBlazimumUiModule
    {
        services.AddSingleton<IBlazimumUiModule, TModule>();
        services.TryAddSingleton<BlazimumUiModuleRegistry>();
        services.TryAddSingleton<IBlazimumErrorMessageResolver, BlazimumErrorMessageResolver>();
        return services;
    }
}
