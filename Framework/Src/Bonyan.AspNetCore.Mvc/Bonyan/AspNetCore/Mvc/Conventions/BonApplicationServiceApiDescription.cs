using System.Reflection;
using Bonyan.Layer.Application.Services;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Builder;

namespace Bonyan.AspNetCore.Mvc.Conventions;

internal static class BonApplicationServiceApiDescriptionExtensions
{
    public static IEndpointConventionBuilder MapBonApplicationServiceApiDescription(
        this IEndpointRouteBuilder endpoints,
        string path)
    {
        return endpoints.MapGet(
                path,
                (IActionDescriptorCollectionProvider actionDescriptors) =>
                    CreateDescription(actionDescriptors))
            .WithName("BonyanApplicationServiceApiDescription")
            .ExcludeFromDescription();
    }

    private static IReadOnlyList<BonRemoteServiceDescription> CreateDescription(
        IActionDescriptorCollectionProvider actionDescriptors)
    {
        var actions = actionDescriptors.ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .Where(action =>
                typeof(IBonApplicationService).IsAssignableFrom(action.ControllerTypeInfo.AsType()))
            .Where(IsMetadataEnabled)
            .ToArray();

        return actions
            .GroupBy(action => action.ControllerName, StringComparer.OrdinalIgnoreCase)
            .Select(group => new BonRemoteServiceDescription(
                group.Key,
                GetContracts(group.First().ControllerTypeInfo.AsType()),
                group
                    .Select(CreateActionDescription)
                    .OrderBy(action => action.Name, StringComparer.Ordinal)
                    .ToArray()))
            .OrderBy(service => service.Name, StringComparer.Ordinal)
            .ToArray();
    }

    private static BonRemoteActionDescription CreateActionDescription(
        ControllerActionDescriptor action)
    {
        var httpMethod = action.ActionConstraints?
            .OfType<HttpMethodActionConstraint>()
            .SelectMany(constraint => constraint.HttpMethods)
            .FirstOrDefault() ?? "POST";

        var route = action.AttributeRouteInfo?.Template ?? string.Empty;
        var parameters = action.Parameters
            .Select(parameter => new BonRemoteParameterDescription(
                parameter.Name,
                GetFriendlyTypeName(parameter.ParameterType),
                parameter.BindingInfo?.BindingSource?.Id ?? "ModelBinding",
                (parameter is ControllerParameterDescriptor controllerParameter &&
                 controllerParameter.ParameterInfo.HasDefaultValue) ||
                IsNullable(parameter.ParameterType)))
            .ToArray();

        return new BonRemoteActionDescription(
            action.MethodInfo.Name,
            ToClientName(action.MethodInfo.Name),
            httpMethod,
            route,
            parameters);
    }

    private static bool IsMetadataEnabled(ControllerActionDescriptor action)
    {
        var classAttribute = BonConventionalControllerOptions.GetRemoteServiceAttribute(
            action.ControllerTypeInfo.AsType());
        if (classAttribute?.IsMetadataEnabled == false)
        {
            return false;
        }

        return action.MethodInfo
                   .GetCustomAttribute<BonRemoteServiceAttribute>(true)?
                   .IsMetadataEnabled != false;
    }

    private static IReadOnlyList<string> GetContracts(Type controllerType)
    {
        return controllerType
            .GetInterfaces()
            .Where(type =>
                type != typeof(IBonApplicationService) &&
                type != typeof(IBonRemoteService) &&
                typeof(IBonApplicationService).IsAssignableFrom(type))
            .Select(type => type.FullName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Cast<string>()
            .Append(controllerType.FullName ?? controllerType.Name)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static bool IsNullable(Type type)
    {
        return !type.IsValueType || Nullable.GetUnderlyingType(type) != null;
    }

    private static string ToClientName(string methodName)
    {
        var name = methodName.EndsWith("Async", StringComparison.Ordinal)
            ? methodName[..^"Async".Length]
            : methodName;

        return name.Length == 0
            ? name
            : char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static string GetFriendlyTypeName(Type type)
    {
        if (type.IsArray)
        {
            return $"{GetFriendlyTypeName(type.GetElementType()!)}[]";
        }

        if (!type.IsGenericType)
        {
            return type.FullName ?? type.Name;
        }

        var name = type.GetGenericTypeDefinition().FullName ?? type.Name;
        name = name[..name.IndexOf('`')];
        return $"{name}<{string.Join(",", type.GetGenericArguments().Select(GetFriendlyTypeName))}>";
    }
}
