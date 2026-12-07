using System.Reflection;
using Bonyan.Layer.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Bonyan.AspNetCore.Mvc.Conventions;

/// <summary>
/// Converts discovered application-service methods into REST actions.
/// </summary>
public sealed class BonApplicationServiceConvention : IApplicationModelConvention
{
    private readonly BonConventionalControllerOptions _options;

    public BonApplicationServiceConvention(BonConventionalControllerOptions options)
    {
        _options = options;
    }

    public void Apply(ApplicationModel application)
    {
        var remoteControllers = application.Controllers
            .Where(controller => _options.ControllerTypes.Contains(controller.ControllerType.AsType()))
            .ToArray();

        foreach (var controller in remoteControllers)
        {
            ConfigureController(controller);
        }

        ValidateRouteCollisions(remoteControllers);
    }

    private void ConfigureController(ControllerModel controller)
    {
        var controllerType = controller.ControllerType.AsType();
        var serviceAttribute = BonConventionalControllerOptions.GetRemoteServiceAttribute(controllerType);

        controller.ControllerName = BonConventionalRouteBuilder.GetControllerName(controllerType, _options);
        controller.ApiExplorer.IsVisible = serviceAttribute?.IsMetadataEnabled != false;

        if (_options.RequireAuthorizationByDefault)
        {
            controller.Filters.Add(new AuthorizeFilter());
        }

        var contractMethods = GetContractMethodMap(controllerType);
        var actionsToRemove = new List<ActionModel>();

        foreach (var action in controller.Actions)
        {
            var contractMethod = contractMethods.GetValueOrDefault(action.ActionMethod);
            if (!IsBusinessAction(controllerType, action.ActionMethod, contractMethod))
            {
                actionsToRemove.Add(action);
                continue;
            }

            var actionAttribute =
                action.ActionMethod.GetCustomAttribute<BonRemoteServiceAttribute>(true) ??
                contractMethod?.GetCustomAttribute<BonRemoteServiceAttribute>(true);

            if (actionAttribute?.IsEnabled == false)
            {
                actionsToRemove.Add(action);
                continue;
            }

            ConfigureAction(controllerType, action, actionAttribute);
        }

        foreach (var action in actionsToRemove)
        {
            controller.Actions.Remove(action);
        }
    }

    private void ConfigureAction(
        Type controllerType,
        ActionModel action,
        BonRemoteServiceAttribute? actionAttribute)
    {
        var httpMethod = BonConventionalRouteBuilder.SelectHttpMethod(action.ActionMethod);
        var routeParameters = GetRouteParameters(action, httpMethod);
        var route = BonConventionalRouteBuilder.Build(
            controllerType,
            action.ActionMethod,
            httpMethod,
            routeParameters
                .Select(parameter => parameter.ParameterName ?? "id")
                .ToArray(),
            _options);

        action.ApiExplorer.IsVisible = actionAttribute?.IsMetadataEnabled != false;
        action.Selectors.Clear();
        action.Selectors.Add(new SelectorModel
        {
            AttributeRouteModel = new AttributeRouteModel(new RouteAttribute(route)),
            ActionConstraints =
            {
                new HttpMethodActionConstraint(new[] { httpMethod })
            }
        });

        ConfigureParameterBinding(action, httpMethod, routeParameters);
    }

    private static void ConfigureParameterBinding(
        ActionModel action,
        string httpMethod,
        IReadOnlyList<ParameterModel> routeParameters)
    {
        var routeParameterSet = routeParameters.ToHashSet();
        var bodyAssigned = false;

        for (var index = 0; index < action.Parameters.Count; index++)
        {
            var parameter = action.Parameters[index];
            if (parameter.BindingInfo != null)
            {
                continue;
            }

            if (parameter.ParameterInfo.ParameterType == typeof(CancellationToken))
            {
                parameter.BindingInfo = new BindingInfo
                {
                    BindingSource = BindingSource.Special
                };
                continue;
            }

            if (routeParameterSet.Contains(parameter))
            {
                var routeName = ReferenceEquals(routeParameters[0], parameter)
                    ? "id"
                    : parameter.ParameterName ?? "id";

                parameter.BindingInfo = new BindingInfo
                {
                    BindingSource = BindingSource.Path,
                    BinderModelName = routeName,
                    BinderType = typeof(BonRouteValueModelBinder)
                };
                continue;
            }

            var isSimple = BonConventionalRouteBuilder.IsSimpleType(parameter.ParameterInfo.ParameterType);
            var canHaveBody =
                httpMethod is "POST" or "PUT" or "PATCH" &&
                !isSimple &&
                !bodyAssigned;

            if (canHaveBody)
            {
                parameter.BindingInfo = new BindingInfo
                {
                    BindingSource = BindingSource.Body
                };
                bodyAssigned = true;
            }
            else
            {
                parameter.BindingInfo = new BindingInfo
                {
                    BindingSource = BindingSource.Query
                };
            }
        }
    }

    private static IReadOnlyList<ParameterModel> GetRouteParameters(
        ActionModel action,
        string httpMethod)
    {
        var businessParameters = action.Parameters
            .Where(parameter =>
                parameter.ParameterInfo.ParameterType != typeof(CancellationToken))
            .ToArray();

        var explicitIds = businessParameters
            .Where(parameter =>
                string.Equals(parameter.ParameterName, "id", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(parameter.ParameterName, "key", StringComparison.OrdinalIgnoreCase) ||
                parameter.ParameterName?.EndsWith("Id", StringComparison.Ordinal) == true)
            .ToList();

        var methodName = action.ActionMethod.Name.EndsWith("Async", StringComparison.Ordinal)
            ? action.ActionMethod.Name[..^"Async".Length]
            : action.ActionMethod.Name;

        var isEntityOperation =
            methodName.StartsWith("Detail", StringComparison.OrdinalIgnoreCase) ||
            methodName.StartsWith("Update", StringComparison.OrdinalIgnoreCase) ||
            methodName.StartsWith("Put", StringComparison.OrdinalIgnoreCase) ||
            methodName.StartsWith("Delete", StringComparison.OrdinalIgnoreCase) ||
            methodName.StartsWith("Remove", StringComparison.OrdinalIgnoreCase);

        if (explicitIds.Count == 0 && isEntityOperation && businessParameters.Length > 0)
        {
            explicitIds.Add(businessParameters[0]);
        }

        return explicitIds;
    }

    private bool IsBusinessAction(
        Type controllerType,
        MethodInfo method,
        MethodInfo? contractMethod)
    {
        if (!method.IsPublic ||
            method.IsStatic ||
            method.IsSpecialName ||
            method.IsGenericMethodDefinition ||
            method.ContainsGenericParameters)
        {
            return false;
        }

        if (method.GetBaseDefinition().DeclaringType == typeof(object))
        {
            return false;
        }

        if (contractMethod != null)
        {
            return true;
        }

        return _options.IncludeMethodsWithoutServiceContract &&
               method.DeclaringType == controllerType;
    }

    private static Dictionary<MethodInfo, MethodInfo> GetContractMethodMap(Type controllerType)
    {
        var result = new Dictionary<MethodInfo, MethodInfo>();

        foreach (var contract in controllerType
                     .GetInterfaces()
                     .Where(type =>
                         type != typeof(IBonApplicationService) &&
                         type != typeof(IBonRemoteService) &&
                         typeof(IBonApplicationService).IsAssignableFrom(type)))
        {
            InterfaceMapping map;
            try
            {
                map = controllerType.GetInterfaceMap(contract);
            }
            catch (ArgumentException)
            {
                continue;
            }

            for (var index = 0; index < map.TargetMethods.Length; index++)
            {
                result[map.TargetMethods[index]] = map.InterfaceMethods[index];
            }
        }

        return result;
    }

    private static void ValidateRouteCollisions(IEnumerable<ControllerModel> controllers)
    {
        var routes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var action in controllers.SelectMany(controller => controller.Actions))
        {
            foreach (var selector in action.Selectors)
            {
                var template = selector.AttributeRouteModel?.Template;
                if (string.IsNullOrWhiteSpace(template))
                {
                    continue;
                }

                var methods = selector.ActionConstraints
                    .OfType<HttpMethodActionConstraint>()
                    .SelectMany(constraint => constraint.HttpMethods)
                    .DefaultIfEmpty("*");

                foreach (var method in methods)
                {
                    var key = $"{method}:{template}";
                    var actionName = $"{action.Controller.ControllerType.FullName}.{action.ActionMethod.Name}";
                    if (routes.TryGetValue(key, out var existingAction))
                    {
                        throw new InvalidOperationException(
                            $"Conventional API route collision for '{method} {template}' between " +
                            $"'{existingAction}' and '{actionName}'. Override one route with " +
                            $"'{nameof(BonRemoteActionAttribute)}'.");
                    }

                    routes[key] = actionName;
                }
            }
        }
    }
}
