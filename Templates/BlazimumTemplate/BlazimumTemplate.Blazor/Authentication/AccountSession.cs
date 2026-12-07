using BlazimumTemplate.Application.Contracts.Account;
using Bonyan.Module.IdentityManagement.Blazimum.Abstractions;

namespace BlazimumTemplate.Blazor.Authentication;

public sealed class AccountSession(
    IAccountAppService accountAppService,
    AccessTokenStore tokenStore,
    BlazimumAuthenticationStateProvider authenticationStateProvider) : IBlazimumIdentitySession
{
    public async Task<AccountTokenDto> LoginAsync(LoginInput input, CancellationToken cancellationToken = default)
    {
        var token = await accountAppService.LoginAsync(input, cancellationToken);
        await tokenStore.SetAsync(token.AccessToken);
        authenticationStateProvider.NotifySignedIn(token.AccessToken);
        return token;
    }

    public async Task<AccountTokenDto> RegisterAsync(RegisterInput input, CancellationToken cancellationToken = default)
    {
        var token = await accountAppService.RegisterAsync(input, cancellationToken);
        await tokenStore.SetAsync(token.AccessToken);
        authenticationStateProvider.NotifySignedIn(token.AccessToken);
        return token;
    }

    public async Task LogoutAsync()
    {
        await tokenStore.RemoveAsync();
        authenticationStateProvider.NotifySignedOut();
    }

    public Task<AccountSecurityDto> GetSecurityAsync(CancellationToken cancellationToken = default) =>
        accountAppService.GetSecurityAsync(cancellationToken);

    public Task<AccountSecurityDto> SetLocalPasswordAsync(
        string password,
        string confirmPassword,
        CancellationToken cancellationToken = default) =>
        accountAppService.SetLocalPasswordAsync(
            new SetLocalPasswordInput(password, confirmPassword),
            cancellationToken);

    public async Task AcceptExternalTokenAsync(string accessToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new ArgumentException("The external access token is required.", nameof(accessToken));
        }

        await tokenStore.SetAsync(accessToken);
        authenticationStateProvider.NotifySignedIn(accessToken);
    }

    async Task IBlazimumIdentitySession.SignInAsync(
        string userName,
        string password,
        CancellationToken cancellationToken)
    {
        await LoginAsync(new LoginInput(userName, password), cancellationToken);
    }

    async Task IBlazimumIdentitySession.RegisterAsync(
        string userName,
        string password,
        string firstName,
        string lastName,
        CancellationToken cancellationToken)
    {
        await RegisterAsync(
            new RegisterInput(userName, password, firstName, lastName),
            cancellationToken);
    }

    async Task IBlazimumIdentitySession.SignOutAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await LogoutAsync();
    }

    async Task IBlazimumIdentitySession.AcceptExternalTokenAsync(
        string accessToken,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await AcceptExternalTokenAsync(accessToken);
    }

    async Task<BlazimumIdentitySecurityState> IBlazimumIdentitySession.GetSecurityAsync(
        CancellationToken cancellationToken)
    {
        var security = await GetSecurityAsync(cancellationToken);
        return new BlazimumIdentitySecurityState(security.HasLocalPassword);
    }

    async Task<BlazimumIdentitySecurityState> IBlazimumIdentitySession.SetLocalPasswordAsync(
        string password,
        string confirmPassword,
        CancellationToken cancellationToken)
    {
        var security = await SetLocalPasswordAsync(password, confirmPassword, cancellationToken);
        return new BlazimumIdentitySecurityState(security.HasLocalPassword);
    }
}
