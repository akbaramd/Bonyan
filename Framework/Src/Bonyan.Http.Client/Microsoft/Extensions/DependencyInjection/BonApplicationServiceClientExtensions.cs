using Bonyan.Http.Client;
using Bonyan.Layer.Application.Services;

namespace Microsoft.Extensions.DependencyInjection;

public static class BonApplicationServiceClientExtensions
{
    public static IHttpClientBuilder AddBonApplicationServiceClient<TService>(
        this IServiceCollection services,
        Action<HttpClient> configureHttpClient,
        Action<BonRemoteServiceClientOptions>? configureProxy = null)
        where TService : class, IBonApplicationService
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureHttpClient);

        var clientName = GetClientName<TService>();
        var options = new BonRemoteServiceClientOptions();
        configureProxy?.Invoke(options);

        services.AddScoped<TService>(serviceProvider =>
        {
            var clientFactory = serviceProvider.GetRequiredService<IHttpClientFactory>();
            return BonApplicationServiceClientProxy<TService>.Create(
                clientFactory.CreateClient(clientName),
                options);
        });

        return services.AddHttpClient(clientName, configureHttpClient);
    }

    public static IHttpClientBuilder AddBonApplicationServiceClient<TService>(
        this IServiceCollection services,
        Uri baseAddress,
        Action<BonRemoteServiceClientOptions>? configureProxy = null)
        where TService : class, IBonApplicationService
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddBonApplicationServiceClient<TService>(
            client => client.BaseAddress = baseAddress,
            configureProxy);
    }

    private static string GetClientName<TService>()
    {
        return $"Bonyan.RemoteService:{typeof(TService).AssemblyQualifiedName}";
    }
}
