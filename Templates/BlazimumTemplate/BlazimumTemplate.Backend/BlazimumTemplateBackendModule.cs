using BlazimumTemplate.Application;
using BlazimumTemplate.Application.Account;
using BlazimumTemplate.Backend.Authentication;
using BlazimumTemplate.Infrastructure;
using Bonyan.AspNetCore.Authentication.Cookie;
using Bonyan.AspNetCore.Authentication.Jwt;
using Bonyan.AspNetCore.Authentication.Oidc;
using Bonyan.AspNetCore.Swagger;
using Bonyan.ExceptionHandling;
using Bonyan.IdentityManagement.AspNetCore.Authentication.Oidc;
using Bonyan.IdentityManagement.WebApi;
using Bonyan.Modularity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace BlazimumTemplate.Backend;

public sealed class BlazimumTemplateBackendModule : BonWebModule
{
    public const string BlazorCorsPolicy = "BlazimumTemplate.Blazor";

    public BlazimumTemplateBackendModule()
    {
        DependOn<BlazimumTemplateApplicationModule>();
        DependOn<BlazimumTemplateInfrastructureModule>();
        DependOn<BonIdentityManagementWebApiModule>();
        DependOn<BonAspNetCoreAuthenticationJwtModule>();
        DependOn<BonIdentityManagementAuthenticationOidcModule>();
        DependOn<BonAspnetCoreSwaggerModule>();
    }

    public override ValueTask OnPreConfigureAsync(
        BonPreConfigurationContext context,
        CancellationToken cancellationToken = default)
    {
        context.Services.PreConfigure<BonAuthenticationJwtOptions>(options =>
        {
            options.Enabled = true;
            options.Issuer = "BlazimumTemplate";
            options.Audience = "BlazimumTemplate.Blazor";
            options.SecretKey =
                "CHANGE-ME-BlazimumTemplate-Development-Key-At-Least-32-Characters";
            options.RequireHttpsMetadata = false;
        });

        // This template authenticates its APIs with first-party JWTs. The Cookie
        // module is still a protocol dependency of OIDC, but its default handler is
        // intentionally disabled because Dejban uses a short-lived external cookie.
        context.Services.PreConfigure<BonAuthenticationCookieOptions>(options =>
        {
            options.Enabled = false;
            options.SetAsDefaultScheme = false;
        });

        context.Services.PreConfigure<BonAuthenticationOidcOptions>(options =>
        {
            options.AuthenticationScheme = DejbanOidcOptions.Scheme;
            options.DisplayName = "Dejban";
            options.SignInScheme = DejbanOidcOptions.ExternalCookieScheme;
            options.SetAsDefaultChallengeScheme = false;
            options.SetAsDefaultSignOutScheme = false;
            options.Authority = "https://dejban.wa-nezam.org/";
            options.ClientId = "BlazimumTemplate";
            options.CallbackPath = "/signin-dejban";
            options.Scopes.Clear();
            options.Scopes.Add("openid");
            options.Scopes.Add("profile");
            options.Scopes.Add("email");
            options.Scopes.Add("phone");
            options.Scopes.Add("identity.national_id");
        });
        return base.OnPreConfigureAsync(context, cancellationToken);
    }

    public override ValueTask OnConfigureAsync(
        BonConfigurationContext context,
        CancellationToken cancellationToken = default)
    {
        context.Services.Configure<ExceptionHandlingOptions>(options =>
        {
            options.ApiExceptionMiddlewareEnabled = true;
        });
        context.Services.Configure<BlazimumTokenOptions>(options =>
        {
            options.Issuer = "BlazimumTemplate";
            options.Audience = "BlazimumTemplate.Blazor";
            options.SecretKey =
                "CHANGE-ME-BlazimumTemplate-Development-Key-At-Least-32-Characters";
        });
        context.Services.AddCors(options =>
        {
            options.AddPolicy(BlazorCorsPolicy, policy =>
            {
                policy
                    .WithOrigins("https://localhost:7201", "http://localhost:5201")
                    .AllowAnyHeader()
                    .AllowAnyMethod();
            });
        });
        context.Services.AddHealthChecks();
        context.Services.AddOptions<DejbanOidcOptions>()
            .BindConfiguration(DejbanOidcOptions.SectionName);
        context.Services.AddTransient<DejbanExternalLoginService>();

        context.Services
            .AddAuthentication()
            .AddCookie(DejbanOidcOptions.ExternalCookieScheme, options =>
            {
                options.Cookie.Name = "__Host-Blazimum.External";
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.Path = "/";
                options.ExpireTimeSpan = TimeSpan.FromMinutes(10);
            });

        context.Services
            .AddOptions<OpenIdConnectOptions>(DejbanOidcOptions.Scheme)
            .PostConfigure<IOptions<DejbanOidcOptions>>((options, configuredOptions) =>
            {
                var configured = configuredOptions.Value;
                options.Authority = configured.Authority;
                options.ClientId = configured.ClientId;
                options.ClientSecret = configured.ClientSecret;
                options.CallbackPath = configured.CallbackPath;
                options.SignInScheme = DejbanOidcOptions.ExternalCookieScheme;
                options.ResponseType = OpenIdConnectResponseType.Code;
                options.ResponseMode = OpenIdConnectResponseMode.Query;
                options.UsePkce = true;
                options.SaveTokens = false;
                options.ProtocolValidator.RequireNonce = configured.RequireNonceValidation;
                options.GetClaimsFromUserInfoEndpoint = true;
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    NameClaimType = "name",
                    RoleClaimType = "role",
                    ValidateIssuer = true
                };
                options.Events.OnRemoteFailure = remoteContext =>
                {
                    remoteContext.HandleResponse();
                    remoteContext.Response.Redirect(
                        $"{configured.BlazorBaseUrl.TrimEnd('/')}/account/external-callback#" +
                        "error=external_provider_failed");
                    return Task.CompletedTask;
                };

                options.Scope.Clear();
                foreach (var scope in configured.Scopes
                             .Where(scope => !string.IsNullOrWhiteSpace(scope))
                             .Distinct(StringComparer.Ordinal))
                {
                    options.Scope.Add(scope);
                }
            });
        return base.OnConfigureAsync(context, cancellationToken);
    }

    public override ValueTask OnApplicationAsync(
        BonWebApplicationContext context,
        CancellationToken cancellationToken = default)
    {
        context.Application.UseCors(BlazorCorsPolicy);
        return base.OnApplicationAsync(context, cancellationToken);
    }

    public override ValueTask OnPostApplicationAsync(
        BonWebApplicationContext context,
        CancellationToken cancellationToken = default)
    {
        context.Application.MapHealthChecks("/health", new HealthCheckOptions());
        context.Application.MapDejbanExternalLoginEndpoints();
        return base.OnPostApplicationAsync(context, cancellationToken);
    }
}
