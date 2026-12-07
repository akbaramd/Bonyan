using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using BlazimumTemplate.Application.Contracts.Account;
using Bonyan.IdentityManagement.Domain.Users;
using Bonyan.IdentityManagement.Domain.Users.DomainServices;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace BlazimumTemplate.Application.Account;

public interface IAccountTokenIssuer
{
    Task<AccountTokenDto> IssueAsync(
        BonIdentityUser user,
        CancellationToken cancellationToken = default);
}

public sealed class AccountTokenIssuer(
    IBonIdentityUserManager userManager,
    IOptions<BlazimumTokenOptions> tokenOptions) : IAccountTokenIssuer
{
    private readonly BlazimumTokenOptions _tokenOptions = tokenOptions.Value;

    public async Task<AccountTokenDto> IssueAsync(
        BonIdentityUser user,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var rolesResult = await userManager.GetUserRolesAsync(user);
        var roles = rolesResult.IsSuccess && rolesResult.Value != null
            ? rolesResult.Value.Select(role => role.Title).Distinct().ToArray()
            : Array.Empty<string>();

        var expiresAt = DateTime.UtcNow.Add(_tokenOptions.Lifetime);
        var userId = user.Id.Value.ToString() ?? string.Empty;
        var displayName = user.Profile?.DisplayName ?? user.UserName;
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId),
            new(ClaimTypes.NameIdentifier, userId),
            new(ClaimTypes.Name, user.UserName),
            new("display_name", displayName)
        };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_tokenOptions.SecretKey)),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            _tokenOptions.Issuer,
            _tokenOptions.Audience,
            claims,
            expires: expiresAt,
            signingCredentials: credentials);

        return new AccountTokenDto(
            new JwtSecurityTokenHandler().WriteToken(token),
            expiresAt,
            userId,
            user.UserName,
            displayName,
            roles);
    }
}
