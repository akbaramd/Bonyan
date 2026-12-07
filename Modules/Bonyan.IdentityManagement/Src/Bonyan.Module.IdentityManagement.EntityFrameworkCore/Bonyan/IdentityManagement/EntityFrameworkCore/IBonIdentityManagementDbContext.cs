using Bonyan.IdentityManagement.Domain.Roles;
using Bonyan.IdentityManagement.Domain.Users;
using Bonyan.IdentityManagement.Domain.Users.UserMeta;
using Bonyan.UserManagement.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Bonyan.IdentityManagement.EntityFrameworkCore;

/// <summary>
/// DbContext for identity management (non-generic). Uses <see cref="BonIdentityUser"/> and <see cref="BonIdentityRole"/>.
/// </summary>
public interface IBonIdentityManagementDbContext : IBonUserManagementDbContext<BonIdentityUser>
{
    DbSet<BonIdentityRole> Roles { get;  }
    DbSet<BonIdentityUserToken> UserTokens { get; }
    DbSet<BonIdentityUserRoles> UserRoles { get;  }
    DbSet<BonIdentityUserClaims> UserClaims { get; }
    DbSet<BonIdentityRoleClaims> RoleClaims { get; }
    DbSet<BonIdentityRoleMeta> RoleMetas { get; }
    DbSet<BonUserMeta> UserMetas { get; }
}
