using BlazimumTemplate.Application.Contracts.Account;
using BlazimumTemplate.Blazor;
using BlazimumTemplate.Blazor.Authentication;
using BlazimumTemplate.Blazor.Shell.Modules;
using BlazorBootstrap;
using Bonyan.Http.Client;
using Bonyan.Module.IdentityManagement.Blazimum;
using Bonyan.Module.IdentityManagement.Blazimum.Abstractions;
using Bonyan.IdentityManagement.Application.Contracts.Administration;
using Bonyan.Module.NotificationManagement.Application.Contracts.Notifications;
using Bonyan.Module.NotificationManagement.Blazimum;
using Bonyan.NotificationManagement.Blazimum;
using Bonyan.Ui.Blazimum.Shell;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddBlazorBootstrap();
builder.Services.AddAuthorizationCore();

builder.Services.AddScoped<AccessTokenStore>();
builder.Services.AddScoped<BearerTokenHandler>();
builder.Services.AddScoped<BlazimumAuthenticationStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(services =>
    services.GetRequiredService<BlazimumAuthenticationStateProvider>());
builder.Services.AddScoped<AccountSession>();
builder.Services.AddScoped<IBlazimumIdentitySession>(services =>
    services.GetRequiredService<AccountSession>());

var backendUrl = builder.Configuration["BackendUrl"] ?? "https://localhost:7101";
builder.Services
    .AddBonApplicationServiceClient<IAccountAppService>(new Uri(backendUrl))
    .AddHttpMessageHandler<BearerTokenHandler>();
builder.Services
    .AddBonApplicationServiceClient<IUserNotificationAppService>(new Uri(backendUrl))
    .AddHttpMessageHandler<BearerTokenHandler>();
builder.Services
    .AddBonApplicationServiceClient<IIdentityAdministrationAppService>(new Uri(backendUrl))
    .AddHttpMessageHandler<BearerTokenHandler>();

builder.Services.AddBlazimumUiModule<CoreUiModule>();
builder.Services.AddIdentityManagementBlazimum(options =>
{
    options.ExternalLoginUrl = $"{backendUrl.TrimEnd('/')}/api/auth/external/dejban/login";
    options.DefaultAuthenticatedPath = string.Empty;
});
builder.Services.AddNotificationManagementBlazimum();

await builder.Build().RunAsync();
