namespace Bonyan.Layer.Application.Services;

public sealed record BonRemoteParameterDescription(
    string Name,
    string Type,
    string Source,
    bool IsOptional);

public sealed record BonRemoteActionDescription(
    string Name,
    string ClientName,
    string HttpMethod,
    string Route,
    IReadOnlyList<BonRemoteParameterDescription> Parameters);

public sealed record BonRemoteServiceDescription(
    string Name,
    IReadOnlyList<string> Contracts,
    IReadOnlyList<BonRemoteActionDescription> Actions);
