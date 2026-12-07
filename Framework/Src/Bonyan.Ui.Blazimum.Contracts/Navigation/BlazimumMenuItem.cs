using System.Security.Claims;

namespace Bonyan.Ui.Blazimum.Navigation;

/// <summary>
/// Describes a single navigation entry. Items can contain children to any depth.
/// </summary>
public sealed class BlazimumMenuItem
{
    public BlazimumMenuItem(string name, string displayName, string? url = null, string? icon = null, int order = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);

        Name = name;
        DisplayName = displayName;
        Url = url;
        Icon = icon;
        Order = order;
    }

    public string Name { get; }
    public string DisplayName { get; set; }
    public string? Url { get; set; }
    public string? Icon { get; set; }
    public int Order { get; set; }
    public string? Badge { get; set; }
    public string? BadgeCssClass { get; set; }
    public string? RequiredPolicy { get; set; }
    public bool RequiresAuthenticatedUser { get; set; } = true;
    public Func<ClaimsPrincipal, bool>? Visibility { get; set; }
    public IDictionary<string, object?> CustomData { get; } = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
    public IList<BlazimumMenuItem> Children { get; } = new List<BlazimumMenuItem>();

    public BlazimumMenuItem AddItem(BlazimumMenuItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var existing = Children.FirstOrDefault(x => string.Equals(x.Name, item.Name, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            Children.Add(item);
            return item;
        }

        return existing;
    }
}
