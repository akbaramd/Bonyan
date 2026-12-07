using Bonyan.Layer.Application.Services;

namespace Bonyan.IdentityManagement.Application.Contracts.Administration;

public interface IIdentityAdministrationAppService : IBonApplicationService
{
    Task<IdentityPageResult<UserAdministrationDto>> GetUsersAsync(IdentityListQuery query, CancellationToken cancellationToken = default);
    Task<UserAdministrationDetailsDto?> GetUserAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<IdentityPageResult<RoleAdministrationDto>> GetRolesAsync(IdentityListQuery query, CancellationToken cancellationToken = default);
    Task<RoleAdministrationDetailsDto?> GetRoleAsync(string roleId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PermissionGroupDto>> GetPermissionCatalogAsync(CancellationToken cancellationToken = default);
    Task UpdateUserRolesAsync(UpdateUserRolesInput input, CancellationToken cancellationToken = default);
    Task AddUserClaimAsync(ChangeClaimInput input, CancellationToken cancellationToken = default);
    Task RemoveUserClaimAsync(ChangeClaimInput input, CancellationToken cancellationToken = default);
    Task SetUserPermissionAsync(SetSubjectPermissionInput input, CancellationToken cancellationToken = default);
    Task AddRoleClaimAsync(ChangeRoleClaimInput input, CancellationToken cancellationToken = default);
    Task RemoveRoleClaimAsync(ChangeRoleClaimInput input, CancellationToken cancellationToken = default);
    Task SetRolePermissionAsync(SetRolePermissionInput input, CancellationToken cancellationToken = default);
}

public sealed record IdentityListQuery(int Page = 1, int PageSize = 20, string? Search = null);
public sealed record IdentityPageResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public sealed record UserAdministrationDto(Guid Id, string UserName, string? Email, string? PhoneNumber, string Status, bool IsLocked);
public sealed record RoleAdministrationDto(string Id, string Title, bool CanBeDeleted);
public sealed record IdentityClaimDto(string Type, string Value, string? Issuer);
public sealed record PermissionDto(string Name, string DisplayName, string? Description, string? ParentName);
public sealed record PermissionGroupDto(string Name, string DisplayName, string? Description, IReadOnlyList<PermissionDto> Permissions);

public sealed record UserAdministrationDetailsDto(
    UserAdministrationDto User,
    IReadOnlyList<RoleAdministrationDto> AssignedRoles,
    IReadOnlyList<RoleAdministrationDto> AvailableRoles,
    IReadOnlyList<IdentityClaimDto> Claims,
    IReadOnlyList<string> DirectPermissions,
    IReadOnlyList<string> EffectivePermissions);

public sealed record RoleAdministrationDetailsDto(
    RoleAdministrationDto Role,
    IReadOnlyList<IdentityClaimDto> Claims,
    IReadOnlyList<string> Permissions);

public sealed record UpdateUserRolesInput(Guid UserId, IReadOnlyList<string> RoleIds);
public sealed record ChangeClaimInput(Guid UserId, string ClaimType, string ClaimValue, string? Issuer = null);
public sealed record SetSubjectPermissionInput(Guid UserId, string Permission, bool Granted);
public sealed record ChangeRoleClaimInput(string RoleId, string ClaimType, string ClaimValue, string? Issuer = null);
public sealed record SetRolePermissionInput(string RoleId, string Permission, bool Granted);
