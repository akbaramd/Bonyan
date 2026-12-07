using Bonyan.IdentityManagement.Application.Contracts.Administration;
using Bonyan.IdentityManagement.Application.Roles;
using Bonyan.IdentityManagement.Application.Roles.Dtos;
using Bonyan.IdentityManagement.Application.Users;
using Bonyan.IdentityManagement.Application.Users.Dtos;
using Bonyan.IdentityManagement.Domain.Roles.DomainServices;
using Bonyan.IdentityManagement.Domain.Roles.ValueObjects;
using Bonyan.IdentityManagement.Permissions;
using Bonyan.Layer.Application.Services;
using Bonyan.UserManagement.Domain.Users.ValueObjects;
using Microsoft.AspNetCore.Authorization;

namespace Bonyan.IdentityManagement.Application.Administration;

[Authorize]
public class IdentityAdministrationAppService(
    IIdentityUserListAppService userList,
    IIdentityUserAppService users,
    IRoleAppService roles,
    IBonIdentityRoleManager roleManager,
    IBonPermissionManager permissions) : BonApplicationService, IIdentityAdministrationAppService
{
    [Authorize(Policy = BonIdentityManagementPermissions.Users.View)]
    public virtual async Task<IdentityPageResult<UserAdministrationDto>> GetUsersAsync(
        IdentityListQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 10, 100);
        var result = await userList.GetPaginatedAsync(new UserFilterDto
        {
            Search = query.Search,
            Skip = (page - 1) * size,
            Take = size
        }, cancellationToken);
        var data = Require(result.IsSuccess, result.Result, result.ErrorMessage);
        return new IdentityPageResult<UserAdministrationDto>(
            data.Results.Select(MapUser).ToList(), data.Page, data.Take, data.TotalCount);
    }

    [Authorize(Policy = BonIdentityManagementPermissions.Users.View)]
    public virtual async Task<UserAdministrationDetailsDto?> GetUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var id = BonUserId.NewId(userId);
        var infoResult = await users.GetUserManageInfoAsync(id);
        if (!infoResult.IsSuccess || infoResult.Result is null) return null;

        var assignedResult = await users.GetUserRolesAsync(id);
        var availableResult = await roles.PaginatedAsync(new RoleFilterDto { Skip = 0, Take = 500 });
        var claimsResult = await users.GetUserClaimsAsync(id);
        var direct = (await permissions.GetDirectUserPermissionsAsync(id)).Distinct().OrderBy(x => x).ToList();
        var effective = (await permissions.GetUserPermissionsAsync(id)).Distinct().OrderBy(x => x).ToList();

        return new UserAdministrationDetailsDto(
            MapUser(infoResult.Result),
            (assignedResult.Result ?? Array.Empty<UserRoleDto>()).Select(x => new RoleAdministrationDto(x.Id.Value, x.Title, true)).ToList(),
            (availableResult.Result?.Results ?? Array.Empty<RoleDto>()).Select(MapRole).ToList(),
            (claimsResult.Result ?? Array.Empty<UserClaimDto>()).Select(x => new IdentityClaimDto(x.ClaimType, x.ClaimValue, x.Issuer)).ToList(),
            direct,
            effective);
    }

    [Authorize(Policy = BonIdentityManagementPermissions.Roles.View)]
    public virtual async Task<IdentityPageResult<RoleAdministrationDto>> GetRolesAsync(
        IdentityListQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 10, 100);
        var result = await roles.PaginatedAsync(new RoleFilterDto
        {
            Search = query.Search,
            Skip = (page - 1) * size,
            Take = size
        });
        var data = Require(result.IsSuccess, result.Result, result.ErrorMessage);
        return new IdentityPageResult<RoleAdministrationDto>(
            data.Results.Select(MapRole).ToList(), data.Page, data.Take, data.TotalCount);
    }

    [Authorize(Policy = BonIdentityManagementPermissions.Roles.View)]
    public virtual async Task<RoleAdministrationDetailsDto?> GetRoleAsync(string roleId, CancellationToken cancellationToken = default)
    {
        var id = BonRoleId.NewId(roleId);
        var roleResult = await roles.DetailAsync(id);
        if (!roleResult.IsSuccess || roleResult.Result is null) return null;
        var domainResult = await roleManager.FindRoleByIdAsync(roleId);
        if (!domainResult.IsSuccess) return null;

        var claims = domainResult.Value.RoleClaims
            .Select(x => new IdentityClaimDto(x.ClaimType, x.ClaimValue, x.Issuer))
            .ToList();
        var granted = (await permissions.GetRolePermissionsAsync(id)).Distinct().OrderBy(x => x).ToList();
        return new RoleAdministrationDetailsDto(MapRole(roleResult.Result), claims, granted);
    }

    [Authorize(Policy = BonIdentityManagementPermissions.Claims.ViewClaims)]
    public virtual Task<IReadOnlyList<PermissionGroupDto>> GetPermissionCatalogAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<PermissionGroupDto> result = permissions.GetAllGroups()
            .OrderBy(x => x.DisplayName)
            .Select(group => new PermissionGroupDto(
                group.Name,
                group.DisplayName,
                group.Description,
                group.GetAllPermissions().Where(x => x.IsEnabled)
                    .Select(x => new PermissionDto(x.Name, x.DisplayName, x.Description, x.Parent?.Name))
                    .ToList()))
            .ToList();
        return Task.FromResult(result);
    }

    [Authorize(Policy = BonIdentityManagementPermissions.Users.ManageRoles)]
    public virtual async Task UpdateUserRolesAsync(UpdateUserRolesInput input, CancellationToken cancellationToken = default)
    {
        var userId = BonUserId.NewId(input.UserId);
        var desired = input.RoleIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var currentResult = await users.GetUserRolesAsync(userId);
        foreach (var role in currentResult.Result ?? Array.Empty<UserRoleDto>())
        {
            if (!desired.Contains(role.Id.Value))
                Ensure(await users.RemoveRoleAsync(new RemoveRoleInputDto { UserId = userId, RoleId = role.Id }));
        }

        var current = (currentResult.Result ?? Array.Empty<UserRoleDto>()).Select(x => x.Id.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var additions = desired.Where(x => !current.Contains(x)).Select(BonRoleId.NewId).ToList();
        if (additions.Count > 0)
            Ensure(await users.AssignRolesAsync(new AssignRolesInputDto { UserId = userId, RoleIds = additions }));
    }

    [Authorize(Policy = BonIdentityManagementPermissions.Users.ManageClaims)]
    public virtual async Task AddUserClaimAsync(ChangeClaimInput input, CancellationToken cancellationToken = default) =>
        Ensure(await users.AddUserClaimAsync(BonUserId.NewId(input.UserId), input.ClaimType, input.ClaimValue, input.Issuer));

    [Authorize(Policy = BonIdentityManagementPermissions.Users.ManageClaims)]
    public virtual async Task RemoveUserClaimAsync(ChangeClaimInput input, CancellationToken cancellationToken = default) =>
        Ensure(await users.RemoveUserClaimAsync(BonUserId.NewId(input.UserId), input.ClaimType, input.ClaimValue));

    [Authorize(Policy = BonIdentityManagementPermissions.Users.ManagePermissions)]
    public virtual async Task SetUserPermissionAsync(SetSubjectPermissionInput input, CancellationToken cancellationToken = default)
    {
        var id = BonUserId.NewId(input.UserId);
        if (input.Granted) await permissions.GrantPermissionToUserAsync(id, input.Permission, "Bonyan.Admin");
        else await permissions.RevokePermissionFromUserAsync(id, input.Permission);
    }

    [Authorize(Policy = BonIdentityManagementPermissions.Roles.ManageClaims)]
    public virtual async Task AddRoleClaimAsync(ChangeRoleClaimInput input, CancellationToken cancellationToken = default)
    {
        var found = await roleManager.FindRoleByIdAsync(input.RoleId);
        if (!found.IsSuccess) throw new InvalidOperationException("Role was not found.");
        var result = await roleManager.AddClaimToRoleAsync(found.Value, input.ClaimType, input.ClaimValue, input.Issuer);
        if (!result.IsSuccess) throw new InvalidOperationException(result.ErrorMessage);
    }

    [Authorize(Policy = BonIdentityManagementPermissions.Roles.ManageClaims)]
    public virtual async Task RemoveRoleClaimAsync(ChangeRoleClaimInput input, CancellationToken cancellationToken = default)
    {
        var found = await roleManager.FindRoleByIdAsync(input.RoleId);
        if (!found.IsSuccess) throw new InvalidOperationException("Role was not found.");
        var result = await roleManager.RemoveClaimFromRoleAsync(found.Value, input.ClaimType, input.ClaimValue);
        if (!result.IsSuccess) throw new InvalidOperationException(result.ErrorMessage);
    }

    [Authorize(Policy = BonIdentityManagementPermissions.Roles.ManagePermissions)]
    public virtual async Task SetRolePermissionAsync(SetRolePermissionInput input, CancellationToken cancellationToken = default)
    {
        var id = BonRoleId.NewId(input.RoleId);
        if (input.Granted) await permissions.GrantPermissionToRoleAsync(id, input.Permission, "Bonyan.Admin");
        else await permissions.RevokePermissionFromRoleAsync(id, input.Permission);
    }

    private static UserAdministrationDto MapUser(UserListDto x) =>
        new(x.Id.Value, x.UserName, x.Email, x.PhoneNumber, x.Status, x.IsLocked);

    private static RoleAdministrationDto MapRole(RoleDto x) => new(x.Id.Value, x.Title, x.CanBeDeleted);

    private static T Require<T>(bool success, T? value, string? error) where T : class =>
        success && value is not null ? value : throw new InvalidOperationException(error ?? "Identity operation failed.");

    private static void Ensure(Bonyan.Layer.Application.Services.ServiceResult result)
    {
        if (!result.IsSuccess) throw new InvalidOperationException(result.ErrorMessage ?? "Identity operation failed.");
    }
}
