using Bonyan.Modularity;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.AspNetCore.Authentication;

public static class BonAspNetCoreAuthenticationExtensions
{
    public static void ConfigureBonyanAuthentication(
        this BonConfigurationContext context,
        Action<BonAspNetCoreAuthenticationOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(configure);

        context.Services.PreConfigure(configure);
    }
}
