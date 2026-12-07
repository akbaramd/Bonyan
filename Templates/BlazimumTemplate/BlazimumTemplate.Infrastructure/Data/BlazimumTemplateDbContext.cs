using Bonyan.EntityFrameworkCore;
using Bonyan.IdentityManagement.Domain.Roles;
using Bonyan.IdentityManagement.Domain.Users;
using Bonyan.IdentityManagement.Domain.Users.UserMeta;
using Bonyan.IdentityManagement.EntityFrameworkCore;
using Bonyan.Module.NotificationManagement.Domain.Notifications;
using Microsoft.EntityFrameworkCore;

namespace BlazimumTemplate.Infrastructure.Data;

public sealed class BlazimumTemplateDbContext : BonDbContext<BlazimumTemplateDbContext>,
    IBonIdentityManagementDbContext,
    IBonNotificationManagementDbContext
{
    public BlazimumTemplateDbContext(DbContextOptions<BlazimumTemplateDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ConfigureIdentityManagement();
        modelBuilder.ConfigureNotificationManagement();
    }

    public DbSet<BonIdentityUser> Users => Set<BonIdentityUser>();
    public DbSet<BonIdentityRole> Roles => Set<BonIdentityRole>();
    public DbSet<BonIdentityUserToken> UserTokens => Set<BonIdentityUserToken>();
    public DbSet<BonIdentityUserRoles> UserRoles => Set<BonIdentityUserRoles>();
    public DbSet<BonIdentityUserClaims> UserClaims => Set<BonIdentityUserClaims>();
    public DbSet<BonIdentityRoleClaims> RoleClaims => Set<BonIdentityRoleClaims>();
    public DbSet<BonIdentityRoleMeta> RoleMetas => Set<BonIdentityRoleMeta>();
    public DbSet<BonUserMeta> UserMetas => Set<BonUserMeta>();
    public DbSet<BonNotification> Notifications { get; set; } = null!;
}
