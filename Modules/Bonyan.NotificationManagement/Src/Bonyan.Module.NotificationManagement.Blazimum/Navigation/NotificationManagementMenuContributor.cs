using Bonyan.Ui.Blazimum.Navigation;

namespace Bonyan.NotificationManagement.Blazimum.Navigation;

/// <summary>
/// Defines the administration navigation owned by Notification Management.
/// </summary>
public sealed class NotificationManagementMenuContributor : IBlazimumMenuContributor
{
    public int Priority => 200;

    public ValueTask ConfigureMenuAsync(BlazimumMenuConfigurationContext context)
    {
        var notifications = context.GetOrAddGroup(
            "NotificationManagement",
            "Notification management",
            200);

        notifications.AddItem(new BlazimumMenuItem(
            "NotificationManagement.Overview",
            "Overview",
            "/admin/notifications/overview",
            "bi bi-speedometer2",
            10));

        var notificationList = notifications.AddItem(new BlazimumMenuItem(
            "NotificationManagement.Notifications",
            "Notifications",
            icon: "bi bi-bell",
            order: 20));

        notificationList.AddItem(new BlazimumMenuItem(
            "NotificationManagement.Notifications.All",
            "All notifications",
            "/admin/notifications/list",
            "bi bi-list-ul",
            10));

        notificationList.AddItem(new BlazimumMenuItem(
            "NotificationManagement.Notifications.Unread",
            "Unread",
            "/admin/notifications/unread",
            "bi bi-envelope",
            20));

        notificationList.AddItem(new BlazimumMenuItem(
            "NotificationManagement.Notifications.Failed",
            "Failed",
            "/admin/notifications/failed",
            "bi bi-exclamation-triangle",
            30));

        notifications.AddItem(new BlazimumMenuItem(
            "NotificationManagement.Templates",
            "Templates",
            "/admin/notifications/templates",
            "bi bi-file-earmark-text",
            30));

        var delivery = notifications.AddItem(new BlazimumMenuItem(
            "NotificationManagement.Delivery",
            "Delivery",
            icon: "bi bi-send",
            order: 40));

        delivery.AddItem(new BlazimumMenuItem(
            "NotificationManagement.Delivery.Providers",
            "Providers",
            "/admin/notifications/providers",
            "bi bi-diagram-3",
            10));

        delivery.AddItem(new BlazimumMenuItem(
            "NotificationManagement.Delivery.History",
            "Delivery history",
            "/admin/notifications/delivery-history",
            "bi bi-clock-history",
            20));

        notifications.AddItem(new BlazimumMenuItem(
            "NotificationManagement.Settings",
            "Settings",
            "/admin/notifications/settings",
            "bi bi-gear",
            50));

        return ValueTask.CompletedTask;
    }
}
