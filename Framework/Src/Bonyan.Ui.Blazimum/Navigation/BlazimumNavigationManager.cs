using System.Security.Claims;
using Bonyan.Ui.Blazimum.Navigation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bonyan.Ui.Blazimum;

public sealed class BlazimumNavigationManager : IBlazimumNavigationManager
{
    private static readonly ClaimsPrincipal AnonymousUser = new(new ClaimsIdentity());
    private readonly IServiceProvider _serviceProvider;

    public BlazimumNavigationManager(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async ValueTask<IReadOnlyList<BlazimumMenuGroup>> GetMenuAsync(CancellationToken cancellationToken = default)
    {
        var user = await GetCurrentUserAsync();
        var context = new BlazimumMenuConfigurationContext(_serviceProvider, user, cancellationToken);

        foreach (var contributor in BlazimumContributorDiscovery.CreateContributors(_serviceProvider))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await contributor.ConfigureMenuAsync(context);
        }

        var options = _serviceProvider.GetService<IOptions<BlazimumNavigationOptions>>()?.Value;
        if (options?.ConfigureMenu is not null)
        {
            await options.ConfigureMenu(context);
        }

        var result = new List<BlazimumMenuGroup>();
        foreach (var group in context.Groups.OrderBy(x => x.Order).ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase))
        {
            var visibleItems = await FilterItemsAsync(group.Items, user, cancellationToken);
            if (visibleItems.Count == 0)
            {
                continue;
            }

            var visibleGroup = new BlazimumMenuGroup(group.Name, group.DisplayName, group.Order);
            foreach (var item in visibleItems)
            {
                visibleGroup.Items.Add(item);
            }

            result.Add(visibleGroup);
        }

        return result;
    }

    private async Task<ClaimsPrincipal> GetCurrentUserAsync()
    {
        var authenticationStateProvider = _serviceProvider.GetService<AuthenticationStateProvider>();
        if (authenticationStateProvider is null)
        {
            return AnonymousUser;
        }

        return (await authenticationStateProvider.GetAuthenticationStateAsync()).User;
    }

    private async Task<IReadOnlyList<BlazimumMenuItem>> FilterItemsAsync(
        IEnumerable<BlazimumMenuItem> items,
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        var result = new List<BlazimumMenuItem>();
        foreach (var item in items.OrderBy(x => x.Order).ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!await IsVisibleAsync(item, user))
            {
                continue;
            }

            var visibleItem = CloneWithoutChildren(item);
            foreach (var child in await FilterItemsAsync(item.Children, user, cancellationToken))
            {
                visibleItem.Children.Add(child);
            }

            if (string.IsNullOrWhiteSpace(visibleItem.Url) && visibleItem.Children.Count == 0)
            {
                continue;
            }

            result.Add(visibleItem);
        }

        return result;
    }

    private async Task<bool> IsVisibleAsync(BlazimumMenuItem item, ClaimsPrincipal user)
    {
        if (item.RequiresAuthenticatedUser && user.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        if (item.Visibility is not null && !item.Visibility(user))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(item.RequiredPolicy))
        {
            return true;
        }

        var authorizationService = _serviceProvider.GetService<IAuthorizationService>();
        var policyProvider = _serviceProvider.GetService<IAuthorizationPolicyProvider>();
        if (authorizationService is null || policyProvider is null)
        {
            return false;
        }

        // A module can contribute navigation before its authorization policies are
        // registered in the current host (especially in a WebAssembly client).
        // Missing policies must hide the affected menu entry, not break the shell.
        if (await policyProvider.GetPolicyAsync(item.RequiredPolicy) is null)
        {
            return false;
        }

        return (await authorizationService.AuthorizeAsync(user, item.RequiredPolicy)).Succeeded;
    }

    private static BlazimumMenuItem CloneWithoutChildren(BlazimumMenuItem source)
    {
        var clone = new BlazimumMenuItem(source.Name, source.DisplayName, source.Url, source.Icon, source.Order)
        {
            Badge = source.Badge,
            BadgeCssClass = source.BadgeCssClass,
            RequiredPolicy = source.RequiredPolicy,
            RequiresAuthenticatedUser = source.RequiresAuthenticatedUser,
            Visibility = source.Visibility
        };

        foreach (var pair in source.CustomData)
        {
            clone.CustomData[pair.Key] = pair.Value;
        }

        return clone;
    }
}
