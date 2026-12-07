using BlazimumTemplate.Application.Contracts.Account;
using BlazimumTemplate.Application.Account;
using BlazimumTemplate.Domain;
using Bonyan.IdentityManagement.Application;
using Bonyan.Module.NotificationManagement.Application;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Bonyan.UnitOfWork;

using Microsoft.Extensions.DependencyInjection;

namespace BlazimumTemplate.Application;

public sealed class BlazimumTemplateApplicationModule : BonModule
{
    public BlazimumTemplateApplicationModule()
    {
        DependOn<BlazimumTemplateDomainModule>();
        DependOn<BonIdentityManagementApplicationModule>();
        DependOn<BonNotificationManagementApplicationModule>();
        DependOn<BonUnitOfWorkModule>();
    }

    public override ValueTask OnConfigureAsync(
        BonConfigurationContext context,
        CancellationToken cancellationToken = default)
    {
        context.Services.AddTransient<IAccountAppService, AccountAppService>();
        context.Services.AddTransient<IAccountTokenIssuer, AccountTokenIssuer>();
        return base.OnConfigureAsync(context, cancellationToken);
    }
}
