using Bonyan.IdentityManagement.Permissions;
using Bonyan.Module.NotificationManagement.Application.Contracts.Permissions;

namespace Bonyan.Module.NotificationManagement.Application.Permissions;

public sealed class BonNotificationManagementPermissionDefinitionProvider : IBonPermissionDefinitionProvider
{
    public void Define(IPermissionDefinitionContext context)
    {
        var group = context.AddGroup(
            BonNotificationManagementPermissions.GroupName,
            "Notification management",
            "Notification delivery, templates, providers and operational settings.");
        var root = group.AddPermission(BonNotificationManagementPermissions.Default, "Notifications", "Access notification administration.");
        root.AddChild(BonNotificationManagementPermissions.View, "View notifications", "Review notification activity and delivery history.");
        root.AddChild(BonNotificationManagementPermissions.Manage, "Manage notifications", "Create, retry and manage notifications.");
        root.AddChild(BonNotificationManagementPermissions.ManageTemplates, "Manage templates", "Create and update notification templates.");
        root.AddChild(BonNotificationManagementPermissions.ManageProviders, "Manage providers", "Configure notification delivery providers.");
        root.AddChild(BonNotificationManagementPermissions.ManageSettings, "Manage settings", "Change notification management settings.");
    }
}
