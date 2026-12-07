using System.Net;
using BlazimumTemplate.Application.Contracts.Account;
using Bonyan.IdentityManagement.Domain.Users;
using Bonyan.IdentityManagement.Domain.Users.DomainServices;
using Bonyan.IdentityManagement.Domain.Users.DomainEvents;
using Bonyan.Application.Exceptions;
using Bonyan.Application.Services;
using Bonyan.UnitOfWork;
using Bonyan.UserManagement.Domain.Users.ValueObjects;

namespace BlazimumTemplate.Application.Account;

public class AccountAppService : BonApplicationService, IAccountAppService
{
    private readonly IBonIdentityUserManager _userManager;
    private readonly IAccountTokenIssuer _tokenIssuer;
    private readonly IBonUnitOfWorkManager _unitOfWorkManager;

    public AccountAppService(
        IBonIdentityUserManager userManager,
        IAccountTokenIssuer tokenIssuer,
        IBonUnitOfWorkManager unitOfWorkManager)
    {
        _userManager = userManager;
        _tokenIssuer = tokenIssuer;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public virtual async Task<AccountTokenDto> LoginAsync(
        LoginInput input,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (input == null ||
            string.IsNullOrWhiteSpace(input.UserName) ||
            string.IsNullOrEmpty(input.Password))
        {
            throw new UnauthorizedAccessException("The user name or password is invalid.");
        }

        var normalizedUserName = input.UserName.Trim();
        var result = await _userManager.FindByUserNameAsync(normalizedUserName);
        if (!result.IsSuccess || result.Value == null ||
            !result.Value.VerifyPassword(input.Password))
        {
            throw new UnauthorizedAccessException("The user name or password is invalid.");
        }

        if (result.Value.IsAccountLocked())
        {
            throw new BonApplicationException(
                BonApplicationErrorKind.Forbidden,
                "The account is locked.",
                "ACCOUNT_LOCKED");
        }

        using var unitOfWork = _unitOfWorkManager.Begin();
        unitOfWork.EnqueueLocalEvent(
            BonIdentityUserSignedInDomainEvent.Create(result.Value, "password"));
        await unitOfWork.CompleteAsync(cancellationToken);
        return await _tokenIssuer.IssueAsync(result.Value, cancellationToken);
    }

    public virtual async Task<AccountTokenDto> RegisterAsync(
        RegisterInput input,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(input);
        if (string.IsNullOrWhiteSpace(input.UserName) ||
            string.IsNullOrWhiteSpace(input.Password) ||
            string.IsNullOrWhiteSpace(input.FirstName) ||
            string.IsNullOrWhiteSpace(input.LastName))
        {
            throw new BonApplicationException(
                BonApplicationErrorKind.InvalidInput,
                "All account fields are required.",
                "ACCOUNT_REQUIRED_FIELDS");
        }

        if (input.UserName.StartsWith("dejban-", StringComparison.OrdinalIgnoreCase))
        {
            throw new BonApplicationException(
                BonApplicationErrorKind.InvalidInput,
                "This user-name prefix is reserved for external sign-in.",
                "ACCOUNT_USERNAME_RESERVED");
        }

        var existing = await _userManager.FindByUserNameAsync(input.UserName);
        if (existing.IsSuccess && existing.Value != null)
        {
            throw new BonApplicationException(
                BonApplicationErrorKind.Conflict,
                "The user name is already registered.",
                "ACCOUNT_USERNAME_TAKEN");
        }

        using var unitOfWork = _unitOfWorkManager.Begin();
        var user = new BonIdentityUser(
            BonUserId.NewId(),
            input.UserName,
            new UserProfile(input.FirstName, input.LastName));

        var created = await _userManager.CreateAsync(user, input.Password);
        created.EnsureSuccess();
        unitOfWork.EnqueueLocalEvent(
            BonIdentityUserSignedInDomainEvent.Create(created.Value, "password-registration"));
        await unitOfWork.CompleteAsync(cancellationToken);
        return await _tokenIssuer.IssueAsync(created.Value, cancellationToken);
    }

    public virtual async Task<AccountSecurityDto> GetSecurityAsync(
        CancellationToken cancellationToken = default)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        return new AccountSecurityDto(user.HasPassword(), user.UserName);
    }

    public virtual async Task<AccountSecurityDto> SetLocalPasswordAsync(
        SetLocalPasswordInput input,
        CancellationToken cancellationToken = default)
    {
        if (input == null)
        {
            throw new ArgumentNullException(nameof(input));
        }

        if (string.IsNullOrWhiteSpace(input.Password) || input.Password.Length < 8)
        {
            throw new BonApplicationException(
                BonApplicationErrorKind.InvalidInput,
                "The password must be at least 8 characters long.",
                "ACCOUNT_PASSWORD_TOO_SHORT");
        }

        if (!string.Equals(input.Password, input.ConfirmPassword, StringComparison.Ordinal))
        {
            throw new BonApplicationException(
                BonApplicationErrorKind.InvalidInput,
                "The password confirmation does not match.",
                "ACCOUNT_PASSWORD_MISMATCH");
        }

        var user = await GetCurrentUserAsync(cancellationToken);
        if (user.HasPassword())
        {
            throw new BonApplicationException(
                BonApplicationErrorKind.Conflict,
                "A local password is already configured for this account.",
                "ACCOUNT_PASSWORD_ALREADY_SET");
        }

        var result = await _userManager.ResetPasswordAsync(user, input.Password);
        result.EnsureSuccess();
        return new AccountSecurityDto(true, user.UserName);
    }

    private async Task<BonIdentityUser> GetCurrentUserAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!BonCurrentUser.IsAuthenticated || !BonCurrentUser.Id.HasValue)
        {
            throw new UnauthorizedAccessException("Authentication is required.");
        }

        var result = await _userManager.FindByIdAsync(BonUserId.NewId(BonCurrentUser.Id.Value));
        if (!result.IsSuccess || result.Value == null)
        {
            throw new UnauthorizedAccessException("The authenticated user no longer exists.");
        }

        return result.Value;
    }
}
