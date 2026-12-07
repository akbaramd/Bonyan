using Bonyan.Modularity.Abstractions;

namespace Bonyan.Domain;

/// <summary>
/// Registers the domain building blocks. Persistence and event transports are
/// supplied by the consuming application's integration modules.
/// </summary>
public class BonDomainModule : BonModule;
