using Bonyan.Layer.Application.Services;

namespace BlazimumTemplate.Application.Contracts.Account;

public interface IAccountAppService : IBonApplicationService
{
    Task<AccountTokenDto> LoginAsync(LoginInput input, CancellationToken cancellationToken = default);

    Task<AccountTokenDto> RegisterAsync(RegisterInput input, CancellationToken cancellationToken = default);

    Task<AccountSecurityDto> GetSecurityAsync(CancellationToken cancellationToken = default);

    Task<AccountSecurityDto> SetLocalPasswordAsync(
        SetLocalPasswordInput input,
        CancellationToken cancellationToken = default);
}

public sealed record LoginInput(string UserName, string Password);

public sealed record RegisterInput(
    string UserName,
    string Password,
    string FirstName,
    string LastName);

public sealed record SetLocalPasswordInput(
    string Password,
    string ConfirmPassword);

public sealed record AccountSecurityDto(bool HasLocalPassword, string UserName);

public sealed record AccountTokenDto(
    string AccessToken,
    DateTimeOffset ExpiresAtUtc,
    string UserId,
    string UserName,
    string DisplayName,
    IReadOnlyCollection<string> Roles);
