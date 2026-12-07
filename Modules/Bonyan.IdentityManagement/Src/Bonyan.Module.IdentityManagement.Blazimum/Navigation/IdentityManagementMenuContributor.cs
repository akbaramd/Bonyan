using Bonyan.Ui.Blazimum.Navigation;

namespace Bonyan.IdentityManagement.Blazimum.Navigation;

/// <summary>
/// Defines the administration navigation owned by Identity Management.
/// </summary>
public sealed class IdentityManagementMenuContributor : IBlazimumMenuContributor
{
    private const string UsersViewPermission = "IdentityManagement.Users.View";
    private const string RolesViewPermission = "IdentityManagement.Roles.View";
    private const string ManagePermissionsPermission = "IdentityManagement.Users.ManagePermissions";
    private const string ViewClaimsPermission = "IdentityManagement.Claims.ViewClaims";
    private const string ManageSessionsPermission = "IdentityManagement.Authentication.ManageSessions";
    private const string ViewLoginHistoryPermission = "IdentityManagement.Authentication.ViewLoginHistory";

    public int Priority => 100;

    public ValueTask ConfigureMenuAsync(BlazimumMenuConfigurationContext context)
    {
        var identity = context.GetOrAddGroup("IdentityManagement", "Identity management", 100);

        identity.AddItem(new BlazimumMenuItem(
            "IdentityManagement.Users",
            "Users",
            "/admin/identity/users",
            "bi bi-people",
            10)
        {
            RequiredPolicy = UsersViewPermission
        });

        identity.AddItem(new BlazimumMenuItem(
            "IdentityManagement.Roles",
            "Roles",
            "/admin/identity/roles",
            "bi bi-person-badge",
            20)
        {
            RequiredPolicy = RolesViewPermission
        });

        var access = identity.AddItem(new BlazimumMenuItem(
            "IdentityManagement.Access",
            "Access control",
            icon: "bi bi-shield-lock",
            order: 30));

        access.AddItem(new BlazimumMenuItem(
            "IdentityManagement.Access.Permissions",
            "Permissions",
            "/admin/identity/permissions",
            "bi bi-key",
            10)
        {
            RequiredPolicy = ManagePermissionsPermission
        });

        access.AddItem(new BlazimumMenuItem(
            "IdentityManagement.Access.Claims",
            "Claims",
            "/admin/identity/claims",
            "bi bi-card-checklist",
            20)
        {
            RequiredPolicy = ViewClaimsPermission
        });

        identity.AddItem(new BlazimumMenuItem(
            "IdentityManagement.Sessions",
            "Sessions",
            "/admin/identity/sessions",
            "bi bi-display",
            40)
        {
            RequiredPolicy = ManageSessionsPermission
        });

        identity.AddItem(new BlazimumMenuItem(
            "IdentityManagement.LoginHistory",
            "Login history",
            "/admin/identity/login-history",
            "bi bi-clock-history",
            50)
        {
            RequiredPolicy = ViewLoginHistoryPermission
        });

        return ValueTask.CompletedTask;
    }
}
