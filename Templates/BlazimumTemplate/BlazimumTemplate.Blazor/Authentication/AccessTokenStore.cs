using Microsoft.JSInterop;

namespace BlazimumTemplate.Blazor.Authentication;

public sealed class AccessTokenStore(IJSRuntime jsRuntime)
{
    private const string StorageKey = "blazimum.access_token";

    public ValueTask<string?> GetAsync() =>
        jsRuntime.InvokeAsync<string?>("localStorage.getItem", StorageKey);

    public ValueTask SetAsync(string accessToken) =>
        jsRuntime.InvokeVoidAsync("localStorage.setItem", StorageKey, accessToken);

    public ValueTask RemoveAsync() =>
        jsRuntime.InvokeVoidAsync("localStorage.removeItem", StorageKey);
}
