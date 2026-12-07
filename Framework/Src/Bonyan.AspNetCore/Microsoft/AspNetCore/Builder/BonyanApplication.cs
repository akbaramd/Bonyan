using System.Reflection;
using Bonyan.AspNetCore;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Microsoft.Hosting;

namespace Microsoft.AspNetCore.Builder;

/// <summary>
/// Creates ASP.NET Core hosts backed by the Bonyan modular application model.
/// </summary>
public static class BonyanWebApplication
{
    public static IBonyanApplicationBuilder CreateModularBuilder<TModule>(
        string serviceKey,
        string serviceTitle,
        params string[] args)
        where TModule : class, IBonModule
    {
        return CreateModularBuilderCore<TModule>(
            serviceKey,
            serviceTitle,
            configure: null,
            args);
    }

    public static IBonyanApplicationBuilder CreateModularBuilder<TModule>(
        string serviceKey,
        string serviceTitle,
        Action<BonConfigurationContext> configure,
        params string[] args)
        where TModule : class, IBonModule
    {
        ArgumentNullException.ThrowIfNull(configure);

        return CreateModularBuilderCore<TModule>(
            serviceKey,
            serviceTitle,
            configure,
            args);
    }

    public static IBonyanApplicationBuilder CreateBuilder(
        string serviceKey,
        string serviceTitle,
        params string[] args)
    {
        return CreateModularBuilder<BonAspNetCoreModule>(
            serviceKey,
            serviceTitle,
            args);
    }

    public static IBonyanApplicationBuilder CreateBuilder(
        string serviceKey,
        string serviceTitle,
        Action<BonConfigurationContext> configure,
        params string[] args)
    {
        return CreateModularBuilder<BonAspNetCoreModule>(
            serviceKey,
            serviceTitle,
            configure,
            args);
    }

    private static IBonyanApplicationBuilder CreateModularBuilderCore<TModule>(
        string serviceKey,
        string serviceTitle,
        Action<BonConfigurationContext>? configure,
        string[]? args)
        where TModule : class, IBonModule
    {
        var normalizedServiceKey = NormalizeServiceKey(serviceKey);
        var normalizedServiceTitle = NormalizeServiceTitle(serviceTitle);

        var serviceInfo = new BonyanServiceInfo(
            normalizedServiceKey,
            normalizedServiceTitle,
            GetServiceVersion<TModule>());

        var webApplicationBuilder =
            WebApplication.CreateBuilder(args ?? Array.Empty<string>());

        // Keep this unconditional only when Autofac is a required
        // part of the Bonyan ASP.NET Core hosting contract.
        webApplicationBuilder.Host.UseBonAutofac();

        var modularApplication =
            new WebBonModularityApplication<TModule>(
                webApplicationBuilder.Services,
                normalizedServiceKey,
                normalizedServiceTitle,
                configure);

        webApplicationBuilder.Services.AddSingleton(serviceInfo);
        webApplicationBuilder.Services.AddSingleton<IWebBonModularityApplication>(
            modularApplication);

        return new BonyanApplicationBuilder(
            modularApplication,
            webApplicationBuilder)
        {
            ServiceInfo = serviceInfo
        };
    }

    private static string NormalizeServiceKey(string serviceKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);

        // Replace this with the canonical BonyanServiceKey
        // normalization and validation implementation.
        return serviceKey.Trim().ToLowerInvariant();
    }

    private static string NormalizeServiceTitle(string serviceTitle)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceTitle);

        return serviceTitle.Trim();
    }

    private static string GetServiceVersion<TModule>()
    {
        var assembly = typeof(TModule).Assembly;

        return assembly
                   .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                   ?.InformationalVersion
               ?? assembly.GetName().Version?.ToString()
               ?? "0.0.0";
    }
}