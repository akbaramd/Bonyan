
using Bonyan.Modularity;
using Bonyan.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.AspNetCore.Authentication
{
    public class BonAspnetCoreAuthenticationModule : BonWebModule
    {
        public BonAspnetCoreAuthenticationModule()
        {
            
            DependOn<BonSecurityModule>();
            DependOn<BonAspNetCoreModule>();
            
        }

        
        public override ValueTask OnPostConfigureAsync(BonPostConfigurationContext context , CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(context);
            cancellationToken.ThrowIfCancellationRequested();

            var authenticationOptions = new BonAspNetCoreAuthenticationOptions();
            context.Services.ExecutePreConfiguredActions(authenticationOptions);
            context.Services.AddSingleton(authenticationOptions);

            var configure = context.Services.GetPreConfigureActions<AuthorizationOptions>();
            
            context.Services.AddAuthorization(c =>
            {
                configure.Configure(c);
            });


            ConfigureAuthentication(context);
            return base.OnPostConfigureAsync(context, cancellationToken);
        }

        private void ConfigureAuthentication(BonPostConfigurationContext context , CancellationToken cancellationToken = default)
        {
            var options = GetPreConfigure<AuthenticationOptions>();
            var bonPreConfigureAction = GetPreConfigure<AuthenticationBuilder>();
            var builder = context.Services.AddAuthentication(manager => { options.Configure(manager); });
            bonPreConfigureAction.Configure(builder);
            
            
        }

        public override ValueTask OnApplicationAsync(BonWebApplicationContext context,CancellationToken  cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(context);
            cancellationToken.ThrowIfCancellationRequested();

            var options = context.Application.Services
                .GetRequiredService<BonAspNetCoreAuthenticationOptions>();

            if (options.UseAuthenticationMiddleware)
            {
                context.Application.UseAuthentication();
            }

            if (options.MapClaimsToBonyanClaimTypes)
            {
                context.Application.UseBonyanClaimsMap();
            }

            if (options.UseAuthorizationMiddleware)
            {
                context.Application.UseAuthorization();
            }

            return base.OnApplicationAsync(context, cancellationToken);
        }
    }
}
