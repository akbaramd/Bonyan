using Bonyan.IdentityManagement.Application.Users.Dtos;
using Bonyan.Application.Dto;
using Bonyan.Application.Services;
using Bonyan.Domain.Repository.Abstractions;

namespace Bonyan.IdentityManagement.Application.Users;

/// <summary>
/// Application service for paginated user list (read-only). Used by Users index.
/// </summary>
public interface IIdentityUserListAppService
{
    Task<ServiceResult<BonPaginatedResult<UserListDto>>> GetPaginatedAsync(UserFilterDto filter, CancellationToken cancellationToken = default);
}
