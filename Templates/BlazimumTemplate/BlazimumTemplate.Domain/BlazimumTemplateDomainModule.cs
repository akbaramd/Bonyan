using Bonyan.IdentityManagement.Domain;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;

namespace BlazimumTemplate.Domain;

public sealed class BlazimumTemplateDomainModule : BonModule
{
    public BlazimumTemplateDomainModule()
    {
        DependOn<BonIdentityManagementDomainModule>();
    }
}
