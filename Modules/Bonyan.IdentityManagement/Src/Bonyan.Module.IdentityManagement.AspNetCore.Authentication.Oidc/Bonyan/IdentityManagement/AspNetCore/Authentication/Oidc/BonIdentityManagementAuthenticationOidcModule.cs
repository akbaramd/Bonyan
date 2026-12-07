using Bonyan.AspNetCore.Authentication.Oidc;
using Bonyan.IdentityManagement.Domain;
using Bonyan.Modularity;
using Bonyan.UnitOfWork;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.IdentityManagement.AspNetCore.Authentication.Oidc;

public sealed class BonIdentityManagementAuthenticationOidcModule : BonWebModule
{
    public BonIdentityManagementAuthenticationOidcModule()
    {
        DependOn<BonAspNetCoreAuthenticationOidcModule>();
        DependOn<BonIdentityManagementDomainModule>();
        DependOn<BonUnitOfWorkModule>();
    }

    public override ValueTask OnConfigureAsync(
        BonConfigurationContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        context.Services.AddTransient<IBonExternalIdentitySignInService, BonExternalIdentitySignInService>();
        return base.OnConfigureAsync(context, cancellationToken);
    }
}
