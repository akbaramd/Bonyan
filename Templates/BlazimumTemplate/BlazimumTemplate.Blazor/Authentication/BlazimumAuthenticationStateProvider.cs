using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;

namespace BlazimumTemplate.Blazor.Authentication;

public sealed class BlazimumAuthenticationStateProvider(AccessTokenStore tokenStore)
    : AuthenticationStateProvider
{
    private static readonly AuthenticationState Anonymous =
        new(new ClaimsPrincipal(new ClaimsIdentity()));

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        var accessToken = await tokenStore.GetAsync();
        var state = CreateAuthenticationState(accessToken);
        if (!string.IsNullOrWhiteSpace(accessToken) &&
            state.User.Identity?.IsAuthenticated != true)
        {
            await tokenStore.RemoveAsync();
        }

        return state;
    }

    public void NotifySignedIn(string accessToken) =>
        NotifyAuthenticationStateChanged(Task.FromResult(CreateAuthenticationState(accessToken)));

    public void NotifySignedOut() =>
        NotifyAuthenticationStateChanged(Task.FromResult(Anonymous));

    private static AuthenticationState CreateAuthenticationState(string? accessToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            return Anonymous;
        }

        try
        {
            var claims = ParseClaims(accessToken).ToArray();
            var expiration = claims.FirstOrDefault(claim => claim.Type == "exp")?.Value;
            if (long.TryParse(expiration, out var seconds) &&
                DateTimeOffset.FromUnixTimeSeconds(seconds) <= DateTimeOffset.UtcNow)
            {
                return Anonymous;
            }

            var identity = new ClaimsIdentity(
                claims,
                authenticationType: "Bearer",
                nameType: ClaimTypes.Name,
                roleType: ClaimTypes.Role);

            return new AuthenticationState(new ClaimsPrincipal(identity));
        }
        catch
        {
            return Anonymous;
        }
    }

    private static IEnumerable<Claim> ParseClaims(string accessToken)
    {
        var payload = accessToken.Split('.')[1]
            .Replace('-', '+')
            .Replace('_', '/');
        payload = payload.PadRight(payload.Length + ((4 - payload.Length % 4) % 4), '=');

        using var document = JsonDocument.Parse(Convert.FromBase64String(payload));
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Array)
            {
                foreach (var value in property.Value.EnumerateArray())
                {
                    yield return new Claim(property.Name, value.ToString());
                }

                continue;
            }

            yield return new Claim(property.Name, property.Value.ToString());
        }
    }
}
