using BlazimumTemplate.Infrastructure.Data;
using Bonyan.IdentityManagement.Domain.Roles;
using Bonyan.IdentityManagement.Domain.Roles.DomainServices;
using Bonyan.IdentityManagement.Domain.Roles.ValueObjects;
using Bonyan.IdentityManagement.Domain.Users;
using Bonyan.IdentityManagement.Domain.Users.DomainServices;
using Bonyan.IdentityManagement.Permissions;
using Bonyan.UnitOfWork;
using Bonyan.UserManagement.Domain.Users.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BlazimumTemplate.Infrastructure.Identity;

public sealed class BlazimumIdentityDataSeeder : IHostedService
{
    public const string AdministratorRoleId = "administrator";
    public const string AdminUserName = "admin";
    public const string AdminDefaultPassword = "Admin@123";

    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<BlazimumIdentityDataSeeder> _logger;

    public BlazimumIdentityDataSeeder(
        IServiceProvider serviceProvider,
        ILogger<BlazimumIdentityDataSeeder> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BlazimumTemplateDbContext>();
        try
        {
            if (!await dbContext.Database.CanConnectAsync(cancellationToken))
            {
                _logger.LogWarning(
                    "Identity data seeding was skipped because the database is unavailable. " +
                    "Create the database and apply migrations before starting the application.");
                return;
            }

            var pendingMigrations = (await dbContext.Database
                    .GetPendingMigrationsAsync(cancellationToken))
                .ToArray();

            if (pendingMigrations.Length > 0)
            {
                _logger.LogWarning(
                    "Identity data seeding was skipped because {MigrationCount} database migration(s) are pending: {PendingMigrations}. " +
                    "Apply migrations explicitly before starting the application.",
                    pendingMigrations.Length,
                    string.Join(", ", pendingMigrations));
                return;
            }

            await RepairLegacySchemaAsync(dbContext, cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Identity data seeding was skipped because database readiness validation failed.");
            return;
        }

        var userManager = scope.ServiceProvider.GetRequiredService<IBonIdentityUserManager>();
        var roleManager = scope.ServiceProvider.GetRequiredService<IBonIdentityRoleManager>();
        var permissionManager = scope.ServiceProvider.GetRequiredService<IBonPermissionManager>();
        var unitOfWorkManager = scope.ServiceProvider.GetRequiredService<IBonUnitOfWorkManager>();
        using var unitOfWork = unitOfWorkManager.Begin();

        var roleId = BonRoleId.FromValue(AdministratorRoleId);
        var roleResult = await roleManager.FindRoleByIdAsync(AdministratorRoleId);
        if (!roleResult.IsSuccess || roleResult.Value == null)
        {
            var createdRole = await roleManager.CreateRoleAsync(
                new BonIdentityRole(roleId, "Administrator", canBeDeleted: false));
            createdRole.EnsureSuccess();
        }

        var userResult = await userManager.FindByUserNameAsync(AdminUserName);
        BonIdentityUser administrator;
        if (!userResult.IsSuccess || userResult.Value == null)
        {
            var user = new BonIdentityUser(
                BonUserId.NewId(),
                AdminUserName,
                new UserProfile("Admin", "User", "Administrator"));
            var createdUser = await userManager.CreateAsync(user, AdminDefaultPassword);
            createdUser.EnsureSuccess();
            administrator = createdUser.Value;
            var assignedRoles = await userManager.AssignRolesAsync(administrator, new[] { roleId });
            assignedRoles.EnsureSuccess();
            _logger.LogInformation("Default administrator account was created.");
        }
        else
        {
            administrator = userResult.Value;
        }

        if (!administrator.HasPassword())
        {
            var passwordResult = await userManager.ResetPasswordAsync(
                administrator,
                AdminDefaultPassword);
            passwordResult.EnsureSuccess();
            _logger.LogInformation(
                "A missing local password was configured for the default administrator account.");
        }

        var grantedPermissions = (await permissionManager.GetRolePermissionsAsync(roleId))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var permission in permissionManager.GetAllPermissions().Where(x => x.IsEnabled))
        {
            if (!grantedPermissions.Contains(permission.Name))
            {
                await permissionManager.GrantPermissionToRoleAsync(
                    roleId,
                    permission.Name,
                    "BlazimumTemplate.Seeder");
            }
        }

        await unitOfWork.CompleteAsync();
    }

    private static async Task RepairLegacySchemaAsync(
        BlazimumTemplateDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (!dbContext.Database.IsSqlServer())
        {
            return;
        }

        // Migrate/EnsureCreated cannot repair databases created by older template revisions when no
        // matching migration exists. These idempotent alterations preserve existing installations.
        const string sql = """
            IF EXISTS
            (
                SELECT 1
                FROM sys.columns AS columns
                INNER JOIN sys.tables AS tables ON tables.object_id = columns.object_id
                INNER JOIN sys.schemas AS schemas ON schemas.schema_id = tables.schema_id
                WHERE schemas.name = N'dbo'
                  AND tables.name = N'Users'
                  AND columns.name = N'GenderId'
                  AND columns.is_nullable = 0
            )
            BEGIN
                ALTER TABLE [dbo].[Users] ALTER COLUMN [GenderId] int NULL;
            END

            IF EXISTS
            (
                SELECT 1
                FROM sys.columns AS columns
                INNER JOIN sys.tables AS tables ON tables.object_id = columns.object_id
                INNER JOIN sys.schemas AS schemas ON schemas.schema_id = tables.schema_id
                WHERE schemas.name = N'dbo'
                  AND tables.name = N'Users'
                  AND columns.name = N'PasswordHash'
                  AND columns.is_nullable = 0
            )
            BEGIN
                ALTER TABLE [dbo].[Users] ALTER COLUMN [PasswordHash] nvarchar(256) NULL;
            END

            IF EXISTS
            (
                SELECT 1
                FROM sys.columns AS columns
                INNER JOIN sys.tables AS tables ON tables.object_id = columns.object_id
                INNER JOIN sys.schemas AS schemas ON schemas.schema_id = tables.schema_id
                WHERE schemas.name = N'dbo'
                  AND tables.name = N'Users'
                  AND columns.name = N'PasswordSalt'
                  AND columns.is_nullable = 0
            )
            BEGIN
                ALTER TABLE [dbo].[Users] ALTER COLUMN [PasswordSalt] varbinary(max) NULL;
            END

            IF OBJECT_ID(N'[dbo].[Notifications]', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[Notifications]
                (
                    [Id] uniqueidentifier NOT NULL,
                    [UserId] nvarchar(256) NULL,
                    [Title] nvarchar(500) NOT NULL,
                    [Message] nvarchar(4000) NOT NULL,
                    [Link] nvarchar(1000) NULL,
                    [IsRead] bit NOT NULL,
                    [ReadAt] datetime2 NULL,
                    [Purpose] nvarchar(100) NULL,
                    [IsSent] bit NOT NULL,
                    [SentAt] datetime2 NULL,
                    [Context] nvarchar(2000) NULL,
                    [IsDeleted] bit NOT NULL,
                    [DeletedAt] datetime2 NULL,
                    [CreatedAt] datetime2 NOT NULL,
                    [ModifiedAt] datetime2 NULL,
                    CONSTRAINT [PK_Notifications] PRIMARY KEY ([Id])
                );

                CREATE INDEX [IX_Notifications_CreatedAt]
                    ON [dbo].[Notifications] ([CreatedAt]);
                CREATE INDEX [IX_Notifications_UserId_IsRead_CreatedAt]
                    ON [dbo].[Notifications] ([UserId], [IsRead], [CreatedAt]);
                CREATE INDEX [IX_Notifications_Unsent_CreatedAt]
                    ON [dbo].[Notifications] ([IsSent], [CreatedAt])
                    WHERE [IsSent] = 0;
            END
            """;

        await dbContext.Database.ExecuteSqlRawAsync(sql, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
