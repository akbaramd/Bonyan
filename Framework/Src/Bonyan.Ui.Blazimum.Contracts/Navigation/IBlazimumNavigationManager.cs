namespace Bonyan.Ui.Blazimum.Navigation;

public interface IBlazimumNavigationManager
{
    ValueTask<IReadOnlyList<BlazimumMenuGroup>> GetMenuAsync(CancellationToken cancellationToken = default);
}
