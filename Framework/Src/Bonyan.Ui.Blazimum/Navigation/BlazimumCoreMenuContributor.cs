using Bonyan.Ui.Blazimum.Navigation;

namespace Bonyan.Ui.Blazimum;

internal sealed class BlazimumCoreMenuContributor : IBlazimumMenuContributor
{
    public int Priority => int.MinValue;

    public ValueTask ConfigureMenuAsync(BlazimumMenuConfigurationContext context)
    {
        var workspace = context.GetOrAddGroup("Workspace", "Workspace", -1000);
        workspace.AddItem(new BlazimumMenuItem("Dashboard", "Dashboard", "/admin", "bi bi-grid", -1000));
        return ValueTask.CompletedTask;
    }
}
