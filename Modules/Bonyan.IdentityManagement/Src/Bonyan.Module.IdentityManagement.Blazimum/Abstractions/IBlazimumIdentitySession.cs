namespace Bonyan.Module.IdentityManagement.Blazimum.Abstractions;

public interface IBlazimumIdentitySession
{
    Task SignInAsync(string userName, string password, CancellationToken cancellationToken = default);

    Task RegisterAsync(
        string userName,
        string password,
        string firstName,
        string lastName,
        CancellationToken cancellationToken = default);

    Task SignOutAsync(CancellationToken cancellationToken = default);

    Task AcceptExternalTokenAsync(string accessToken, CancellationToken cancellationToken = default);

    Task<BlazimumIdentitySecurityState> GetSecurityAsync(CancellationToken cancellationToken = default);

    Task<BlazimumIdentitySecurityState> SetLocalPasswordAsync(
        string password,
        string confirmPassword,
        CancellationToken cancellationToken = default);
}

public sealed record BlazimumIdentitySecurityState(bool HasLocalPassword);
