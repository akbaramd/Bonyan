namespace BlazimumTemplate.Application.Account;

public sealed class BlazimumTokenOptions
{
    public string Issuer { get; set; } = "BlazimumTemplate";

    public string Audience { get; set; } = "BlazimumTemplate.Blazor";

    public string SecretKey { get; set; } =
        "CHANGE-ME-BlazimumTemplate-Development-Key-At-Least-32-Characters";

    public TimeSpan Lifetime { get; set; } = TimeSpan.FromHours(8);
}
