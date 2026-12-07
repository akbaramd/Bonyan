using System.Threading;
using System.Threading.Tasks;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Bonyan.Module.NotificationManagement.Abstractions;
using Bonyan.Module.NotificationManagement.Abstractions.Providers;
using Bonyan.Module.NotificationManagement.Application.Providers;
using Bonyan.Module.NotificationManagement.Application.Contracts;
using Bonyan.Module.NotificationManagement.Application.Contracts.Notifications;
using Bonyan.Module.NotificationManagement.Application.Notifications;
using Bonyan.Module.NotificationManagement.Domain;
using Bonyan.Module.NotificationManagement.Domain.Notifications.Repositories;
using Bonyan.IdentityManagement.Domain;
using Bonyan.IdentityManagement;
using Bonyan.IdentityManagement.Permissions;
using Bonyan.Module.NotificationManagement.Application.Permissions;
using Bonyan.Mediators;
using Bonyan.UnitOfWork;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.Module.NotificationManagement.Application;

public class BonNotificationManagementApplicationModule : BonModule
{
    public BonNotificationManagementApplicationModule()
    {
        DependOn([
            typeof(BonNotificationManagementDomainModule),
            typeof(BonNotificationManagementAbstractionsModule),
            typeof(BonNotificationManagementApplicationContractsModule),
            typeof(BonIdentityManagementDomainModule),
            typeof(BonIdentityManagementModule),
            typeof(BonMediatorModule),
            typeof(BonUnitOfWorkModule)
        ]);
    }


    public override ValueTask OnPreConfigureAsync(BonPreConfigurationContext context , CancellationToken cancellationToken = default)
    {
        context.Services.AddTransient<INotificationSender,NotificationSender>();
        context.Services.AddSingleton<NotificationProviderResolver>();
        context.Services.AddTransient<IUserNotificationAppService, UserNotificationAppService>();
        context.Services.AddTransient<IBonPermissionDefinitionProvider, BonNotificationManagementPermissionDefinitionProvider>();
        return base.OnPreConfigureAsync(context, cancellationToken);
    }
} 
