namespace Bonyan.Ui.Blazimum.Shell;

public sealed record BlazimumUiContribution(
    string Slot,
    Type ComponentType,
    int Order = 0,
    IDictionary<string, object>? Parameters = null);
