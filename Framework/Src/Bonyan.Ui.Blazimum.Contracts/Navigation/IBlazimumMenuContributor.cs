namespace Bonyan.Ui.Blazimum.Navigation;

/// <summary>
/// Implemented by each module that contributes entries to the administration navigation.
/// Contributors are discovered automatically when their assembly is loaded.
/// </summary>
public interface IBlazimumMenuContributor
{
    int Priority => 0;

    ValueTask ConfigureMenuAsync(BlazimumMenuConfigurationContext context);
}
