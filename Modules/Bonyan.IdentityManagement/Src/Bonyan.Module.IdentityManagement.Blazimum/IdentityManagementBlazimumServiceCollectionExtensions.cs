using Bonyan.Ui.Blazimum.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.Module.IdentityManagement.Blazimum;

public static class IdentityManagementBlazimumServiceCollectionExtensions
{
    private static readonly string[] NavigationPolicies =
    [
        "IdentityManagement.Users.View",
        "IdentityManagement.Roles.View",
        "IdentityManagement.Users.ManagePermissions",
        "IdentityManagement.Claims.ViewClaims",
        "IdentityManagement.Authentication.ManageSessions",
        "IdentityManagement.Authentication.ViewLoginHistory"
    ];

    public static IServiceCollection AddIdentityManagementBlazimum(
        this IServiceCollection services,
        Action<BlazimumIdentityOptions>? configure = null)
    {
        if (configure != null)
        {
            services.Configure(configure);
        }
        else
        {
            services.Configure<BlazimumIdentityOptions>(_ => { });
        }

        // These policies control client-side navigation visibility. Authorization
        // for management operations remains enforced by the backend endpoints.
        services.AddAuthorizationCore(options =>
        {
            foreach (var policyName in NavigationPolicies)
            {
                options.AddPolicy(policyName, policy => policy.RequireAuthenticatedUser());
            }
        });

        services.AddBlazimumUiModule<IdentityManagementBlazimumModule>();
        return services;
    }
}
