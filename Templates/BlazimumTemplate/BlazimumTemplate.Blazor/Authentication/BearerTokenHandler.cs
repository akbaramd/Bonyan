using System.Net.Http.Headers;
using System.Net;

namespace BlazimumTemplate.Blazor.Authentication;

public sealed class BearerTokenHandler(
    AccessTokenStore tokenStore,
    BlazimumAuthenticationStateProvider authenticationStateProvider) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var accessToken = await tokenStore.GetAsync();
        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized &&
            !string.IsNullOrWhiteSpace(accessToken))
        {
            await tokenStore.RemoveAsync();
            authenticationStateProvider.NotifySignedOut();
        }

        return response;
    }
}
