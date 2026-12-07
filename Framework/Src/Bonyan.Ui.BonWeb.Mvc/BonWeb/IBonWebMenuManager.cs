using System.Security.Claims;
using Bonyan.Ui.BonWeb.Mvc.Contracts.BonWeb;

namespace Bonyan.Ui.BonWeb.Mvc.BonWeb;

/// <summary>
/// Manages menu providers and resolves menu items for the dashboard.
/// </summary>
public interface IBonWebMenuManager
{
    void RegisterProvider(IBonWebMenuProvider provider);
    Task<IEnumerable<BonWebMenuItem>> GetMenuItemsAsync(string location, ClaimsPrincipal? user = null);
}
