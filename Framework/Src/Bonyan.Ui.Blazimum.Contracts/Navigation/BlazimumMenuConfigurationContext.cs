using System.Security.Claims;

namespace Bonyan.Ui.Blazimum.Navigation;

public sealed class BlazimumMenuConfigurationContext
{
    private readonly List<BlazimumMenuGroup> _groups = new();

    public BlazimumMenuConfigurationContext(IServiceProvider serviceProvider, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        ServiceProvider = serviceProvider;
        User = user;
        CancellationToken = cancellationToken;
    }

    public IServiceProvider ServiceProvider { get; }
    public ClaimsPrincipal User { get; }
    public CancellationToken CancellationToken { get; }
    public IReadOnlyList<BlazimumMenuGroup> Groups => _groups.AsReadOnly();

    public BlazimumMenuGroup GetOrAddGroup(string name, string displayName, int order = 0)
    {
        var group = _groups.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
        if (group is not null)
        {
            return group;
        }

        group = new BlazimumMenuGroup(name, displayName, order);
        _groups.Add(group);
        return group;
    }
}
