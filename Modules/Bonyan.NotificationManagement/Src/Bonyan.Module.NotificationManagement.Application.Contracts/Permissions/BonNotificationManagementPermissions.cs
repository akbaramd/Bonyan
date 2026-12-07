namespace Bonyan.Module.NotificationManagement.Application.Contracts.Permissions;

public static class BonNotificationManagementPermissions
{
    public const string GroupName = "NotificationManagement";
    public const string Default = GroupName;
    public const string View = Default + ".View";
    public const string Manage = Default + ".Manage";
    public const string ManageTemplates = Default + ".Templates.Manage";
    public const string ManageProviders = Default + ".Providers.Manage";
    public const string ManageSettings = Default + ".Settings.Manage";
}
