using Bonyan.Ui.Blazimum.Navigation;

namespace BlazimumTemplate.Blazor.Navigation;

public sealed class OrganizationMenuContributor : IBlazimumMenuContributor
{
    public int Priority => 0;

    public ValueTask ConfigureMenuAsync(BlazimumMenuConfigurationContext context)
    {
        var workspace = context.GetOrAddGroup("Workspace", "Workspace", 0);

        var organizations = workspace.AddItem(new BlazimumMenuItem(
            "Organizations",
            "Organizations",
            icon: "bi bi-buildings",
            order: 20));

        organizations.AddItem(new BlazimumMenuItem(
            "Organizations.Directory",
            "Organization directory",
            "/admin/organizations",
            "bi bi-building",
            10));

        organizations.AddItem(new BlazimumMenuItem(
            "Organizations.Members",
            "Members",
            "/admin/organizations/members",
            "bi bi-person-lines-fill",
            20));

        organizations.AddItem(new BlazimumMenuItem(
            "Organizations.Units",
            "Units and teams",
            "/admin/organizations/units",
            "bi bi-diagram-2",
            30));

        organizations.AddItem(new BlazimumMenuItem(
            "Organizations.Settings",
            "Organization settings",
            "/admin/organizations/settings",
            "bi bi-gear",
            40));

        return ValueTask.CompletedTask;
    }
}
