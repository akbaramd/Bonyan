using BlazimumTemplate.Domain;
using BlazimumTemplate.Infrastructure.Data;
using BlazimumTemplate.Infrastructure.Identity;

using Bonyan.DependencyInjection;
using Bonyan.EntityFrameworkCore;
using Bonyan.IdentityManagement.EntityFrameworkCore;
using Bonyan.Module.NotificationManagement.Domain.Notifications.Repositories;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Repositories;

namespace BlazimumTemplate.Infrastructure;

public sealed class BlazimumTemplateInfrastructureModule : BonModule
{
    internal const string DevelopmentConnectionString =
        "Server=(localdb)\\mssqllocaldb;Database=BlazimumTemplate;Trusted_Connection=True;TrustServerCertificate=True;";

    public BlazimumTemplateInfrastructureModule()
    {
        DependOn<BlazimumTemplateDomainModule>();
        DependOn<BonIdentityManagementEntityFrameworkCoreModule>();
    }

    public override ValueTask OnConfigureAsync(
        BonConfigurationContext context,
        CancellationToken cancellationToken = default)
    {
        context.AddDbContext<BlazimumTemplateDbContext>(options =>
        {
            options.AddDefaultRepositories();
            options.UseSqlServer(DevelopmentConnectionString);
        });
        context.Services.AddHostedService<BlazimumIdentityDataSeeder>();
        context.Services.AddTransient<IBonNotificationRepository, BonEfCoreNotificationRepository>();
        context.Services.AddTransient<IBonNotificationReadOnlyRepository, BonEfCoreNotificationReadOnlyRepository>();
        return base.OnConfigureAsync(context, cancellationToken);
    }
}
