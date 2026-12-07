using Bonyan.IdentityManagement.Application.Base;
using Bonyan.IdentityManagement.Application.Roles.Dtos;
using Bonyan.IdentityManagement.Domain.Roles;
using Bonyan.IdentityManagement.Domain.Roles.DomainServices;
using Bonyan.IdentityManagement.Domain.Roles.Repositories;
using Bonyan.IdentityManagement.Domain.Roles.ValueObjects;
using Bonyan.Application.Services;
using Microsoft.Extensions.Logging;

namespace Bonyan.IdentityManagement.Application.Roles;

/// <summary>
/// Role application service. Base CRUD from <see cref="AbstractIdentityCrudAppService{TEntity,TKey,TFilterDto,TGetOutputDto,TCreateInput,TUpdateInput}"/>,
/// implemented with <see cref="IBonIdentityRoleManager"/> for create/update/delete.
/// </summary>
public class RoleAppService : AbstractIdentityCrudAppService<BonIdentityRole, BonRoleId, RoleFilterDto, RoleDto, RoleCreateDto, RoleUpdateDto>, IRoleAppService
{
    protected IBonIdentityRoleManager RoleManager => LazyServiceProvider.LazyGetRequiredService<IBonIdentityRoleManager>();

    public override async Task<ServiceResult<RoleDto>> CreateAsync(RoleCreateDto input, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (input == null)
            return ServiceResult<RoleDto>.Failure("Input cannot be null.", "NullInput");

        var normalizedId = RoleKeyNormalizer.Normalize(input.Id);
        if (string.IsNullOrEmpty(normalizedId))
            return ServiceResult<RoleDto>.Failure("Role Id (key) cannot be empty after normalization.", "InvalidId");

        var id = BonRoleId.NewId(normalizedId);
        var role = new BonIdentityRole(id, input.Title, input.CanBeDeleted);
        var domainResult = await RoleManager.CreateRoleAsync(role);
        if (domainResult.IsFailure)
            return ServiceResult<RoleDto>.Failure(domainResult.ErrorMessage ?? "Failed to create role.", "CreateFailed");
        if (CurrentUnitOfWork is { } unitOfWork) await unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<RoleDto>.Success(MapToDto(role));
    }

    public override async Task<ServiceResult<RoleDto>> UpdateAsync(BonRoleId id, RoleUpdateDto input, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (input == null)
            return ServiceResult<RoleDto>.Failure("Input cannot be null.", "NullInput");

        cancellationToken.ThrowIfCancellationRequested();
        var findResult = await RoleManager.FindRoleByIdAsync(id.Value);
        if (findResult.IsFailure || findResult.Value == null)
            return ServiceResult<RoleDto>.Failure("Role not found.", "NotFound");

        var role = findResult.Value;
        role.UpdateTitle(input.Title);
        if (input.CanBeDeleted) role.MarkAsDeletable(); else role.MarkAsNonDeletable();
        var domainResult = await RoleManager.UpdateRoleAsync(role);
        if (domainResult.IsFailure)
            return ServiceResult<RoleDto>.Failure(domainResult.ErrorMessage ?? "Failed to update role.", "UpdateFailed");
        if (CurrentUnitOfWork is { } unitOfWork) await unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<RoleDto>.Success(MapToDto(role));
    }

    public override async Task<ServiceResult> DeleteAsync(BonRoleId id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var findResult = await RoleManager.FindRoleByIdAsync(id.Value);
        if (findResult.IsFailure || findResult.Value == null)
            return ServiceResult.Failure("Role not found.", "NotFound");

        var role = findResult.Value;
        if (!role.CanBeDeleted)
            return ServiceResult.Failure("This role cannot be deleted because it is marked as non-deletable.", "CannotDelete");

        var domainResult = await RoleManager.DeleteRoleAsync(role);
        if (domainResult.IsFailure)
            return ServiceResult.Failure(domainResult.ErrorMessage ?? "Failed to delete role.", "DeleteFailed");
        if (CurrentUnitOfWork is { } unitOfWork) await unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult.Success();
    }

    protected override IQueryable<BonIdentityRole> ApplyFiltering(IQueryable<BonIdentityRole> query, RoleFilterDto input)
    {
        if (string.IsNullOrWhiteSpace(input.Search)) return query;
        var search = input.Search.Trim().ToLowerInvariant();
        return query.Where(r => r.Title != null && r.Title.ToLower().Contains(search));
    }
}
