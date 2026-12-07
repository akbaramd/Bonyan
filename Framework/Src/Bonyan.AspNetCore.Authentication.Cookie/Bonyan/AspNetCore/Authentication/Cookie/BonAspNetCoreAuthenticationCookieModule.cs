using Bonyan.Modularity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Http;
using Bonyan.AspNetCore.Authentication;

namespace Bonyan.AspNetCore.Authentication.Cookie
{
    public class BonAspNetCoreAuthenticationCookieModule : BonWebModule
    {
        public BonAspNetCoreAuthenticationCookieModule()
        {
            DependOn<BonAspnetCoreAuthenticationModule>();
        }

        public override ValueTask OnPreConfigureAsync(BonPreConfigurationContext context, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(context);
            cancellationToken.ThrowIfCancellationRequested();

            context.PreConfigure<AuthenticationBuilder>(c =>
            {
                var cookieOptions = new BonAuthenticationCookieOptions();
                context.Services.ExecutePreConfiguredActions(cookieOptions);
                context.Services.AddSingleton(cookieOptions);
                
                if (!cookieOptions.Enabled)
                {
                    return;
                }

                if (string.IsNullOrWhiteSpace(cookieOptions.AuthenticationScheme))
                {
                    throw new InvalidOperationException("Cookie authentication requires a non-empty authentication scheme.");
                }

                if (cookieOptions.SetAsDefaultScheme)
                {
                    c.Services.PostConfigure<AuthenticationOptions>(options =>
                    {
                        options.DefaultScheme ??= cookieOptions.AuthenticationScheme;
                        options.DefaultAuthenticateScheme ??= cookieOptions.AuthenticationScheme;
                        options.DefaultChallengeScheme ??= cookieOptions.AuthenticationScheme;
                        options.DefaultSignInScheme ??= cookieOptions.AuthenticationScheme;
                        options.DefaultSignOutScheme ??= cookieOptions.AuthenticationScheme;
                    });
                }

                c.AddCookie(cookieOptions.AuthenticationScheme, options =>
                {
                    options.Cookie.Name = cookieOptions.CookieName;
                    options.ExpireTimeSpan = cookieOptions.SessionTimeout ?? cookieOptions.ExpireTimeSpan;
                    options.SlidingExpiration = cookieOptions.SlidingExpiration;
                    options.LoginPath = cookieOptions.LoginPath;
                    options.LogoutPath = cookieOptions.LogoutPath;
                    options.AccessDeniedPath = cookieOptions.AccessDeniedPath;
                    options.ReturnUrlParameter = cookieOptions.ReturnUrlParameter;
                    options.Cookie.HttpOnly = cookieOptions.HttpOnly;
                    options.Cookie.SecurePolicy = cookieOptions.RequireHttps
                        ? CookieSecurePolicy.Always
                        : cookieOptions.SecurePolicy;
                    options.Cookie.SameSite = cookieOptions.SameSite;

                    if (!string.IsNullOrWhiteSpace(cookieOptions.Domain))
                    {
                        options.Cookie.Domain = cookieOptions.Domain;
                    }

                    if (!string.IsNullOrWhiteSpace(cookieOptions.Path))
                    {
                        options.Cookie.Path = cookieOptions.Path;
                    }

                    cookieOptions.ConfigureCookie?.Invoke(options);

                    if (cookieOptions.ValidateInterval)
                    {
                        var existingValidatePrincipal = options.Events.OnValidatePrincipal;
                        options.Events.OnValidatePrincipal = async validationContext =>
                        {
                            await existingValidatePrincipal(validationContext).ConfigureAwait(false);

                            if (validationContext.Principal?.Identity?.IsAuthenticated == true)
                            {
                                await ValidatePrincipalAsync(validationContext, cookieOptions)
                                    .ConfigureAwait(false);
                            }
                        };
                    }
                });
            });

            return base.OnPreConfigureAsync(context, cancellationToken);
        }

        private static async Task ValidatePrincipalAsync(
            CookieValidatePrincipalContext context,
            BonAuthenticationCookieOptions cookieOptions)
        {
            var issuedUtc = context.Properties.IssuedUtc;

            if (issuedUtc.HasValue &&
                DateTimeOffset.UtcNow - issuedUtc.Value < cookieOptions.ValidationInterval)
            {
                return;
            }

            var validators = context.HttpContext.RequestServices
                .GetServices<IBonCookiePrincipalValidator>()
                .ToArray();

            if (validators.Length == 0)
            {
                return;
            }

            foreach (var validator in validators)
            {
                await validator.ValidateAsync(context, context.HttpContext.RequestAborted)
                    .ConfigureAwait(false);

                if (context.Principal?.Identity?.IsAuthenticated != true)
                {
                    return;
                }
            }

            if (cookieOptions.RenewPrincipalAfterValidation)
            {
                context.ShouldRenew = true;
            }
        }
    }
}
