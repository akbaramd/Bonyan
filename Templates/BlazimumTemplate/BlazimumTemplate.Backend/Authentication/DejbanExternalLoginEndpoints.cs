using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BlazimumTemplate.Backend.Authentication;

public static class DejbanExternalLoginEndpoints
{
    public static IEndpointRouteBuilder MapDejbanExternalLoginEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/auth/external/dejban/login", BeginLoginAsync)
            .WithName("BeginDejbanExternalLogin")
            .WithTags("External Authentication")
            .AllowAnonymous();
        endpoints.MapGet("/api/auth/external/dejban/complete", CompleteLoginAsync)
            .WithName("CompleteDejbanExternalLogin")
            .WithTags("External Authentication")
            .AllowAnonymous();
        return endpoints;
    }

    private static async Task BeginLoginAsync(
        HttpContext context,
        IOptions<DejbanOidcOptions> configuredOptions)
    {
        var options = configuredOptions.Value;
        if (!options.Enabled ||
            string.IsNullOrWhiteSpace(options.ClientId) ||
            (options.RequireClientSecret && string.IsNullOrWhiteSpace(options.ClientSecret)))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsync(
                "Dejban OIDC is not configured. Set Authentication:Dejban:ClientId and ClientSecret.");
            return;
        }

        await context.ChallengeAsync(
            DejbanOidcOptions.Scheme,
            new AuthenticationProperties
            {
                RedirectUri = "/api/auth/external/dejban/complete"
            });
    }

    private static async Task CompleteLoginAsync(
        HttpContext context,
        DejbanExternalLoginService externalLoginService,
        ILogger<DejbanExternalLoginService> logger,
        IOptions<DejbanOidcOptions> configuredOptions)
    {
        var options = configuredOptions.Value;
        var authentication = await context.AuthenticateAsync(
            DejbanOidcOptions.ExternalCookieScheme);

        if (!authentication.Succeeded || authentication.Principal == null)
        {
            RedirectToBlazor(context, options, error: "external_authentication_failed");
            return;
        }

        try
        {
            var token = await externalLoginService.SignInAsync(
                authentication.Principal,
                context.RequestAborted);
            await context.SignOutAsync(DejbanOidcOptions.ExternalCookieScheme);
            RedirectToBlazor(context, options, accessToken: token.AccessToken);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to create or link the Dejban external account.");
            await context.SignOutAsync(DejbanOidcOptions.ExternalCookieScheme);
            RedirectToBlazor(context, options, error: "external_account_link_failed");
        }
    }

    private static void RedirectToBlazor(
        HttpContext context,
        DejbanOidcOptions options,
        string? accessToken = null,
        string? error = null)
    {
        var fragment = accessToken != null
            ? $"access_token={Uri.EscapeDataString(accessToken)}"
            : $"error={Uri.EscapeDataString(error ?? "external_authentication_failed")}";
        context.Response.Redirect(
            $"{options.BlazorBaseUrl.TrimEnd('/')}/account/external-callback#{fragment}");
    }
}
