namespace Bonyan.Ui.Blazimum.Navigation;

/// <summary>
/// Groups related module navigation entries under a stable key.
/// </summary>
public sealed class BlazimumMenuGroup
{
    public BlazimumMenuGroup(string name, string displayName, int order = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);

        Name = name;
        DisplayName = displayName;
        Order = order;
    }

    public string Name { get; }
    public string DisplayName { get; set; }
    public int Order { get; set; }
    public IList<BlazimumMenuItem> Items { get; } = new List<BlazimumMenuItem>();

    public BlazimumMenuItem AddItem(BlazimumMenuItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var existing = Items.FirstOrDefault(x => string.Equals(x.Name, item.Name, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            Items.Add(item);
            return item;
        }

        return existing;
    }
}
