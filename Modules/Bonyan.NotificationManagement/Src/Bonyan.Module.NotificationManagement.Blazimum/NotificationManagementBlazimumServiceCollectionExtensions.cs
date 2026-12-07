using Bonyan.Module.NotificationManagement.Blazimum;
using Bonyan.Ui.Blazimum.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.NotificationManagement.Blazimum;

public static class NotificationManagementBlazimumServiceCollectionExtensions
{
    public static IServiceCollection AddNotificationManagementBlazimum(this IServiceCollection services)
    {
        services.AddBlazimumUiModule<NotificationManagementBlazimumModule>();
        return services;
    }
}
