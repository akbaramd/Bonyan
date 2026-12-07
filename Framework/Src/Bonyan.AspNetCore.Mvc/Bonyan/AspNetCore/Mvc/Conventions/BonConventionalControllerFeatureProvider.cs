using System.Reflection;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace Bonyan.AspNetCore.Mvc.Conventions;

/// <summary>
/// Makes application-service classes visible to ASP.NET Core MVC as POCO controllers.
/// </summary>
public sealed class BonConventionalControllerFeatureProvider : ControllerFeatureProvider
{
    private readonly BonConventionalControllerOptions _options;

    public BonConventionalControllerFeatureProvider(BonConventionalControllerOptions options)
    {
        _options = options;
    }

    protected override bool IsController(TypeInfo typeInfo)
    {
        return base.IsController(typeInfo) ||
               _options.ControllerTypes.Contains(typeInfo.AsType());
    }
}
