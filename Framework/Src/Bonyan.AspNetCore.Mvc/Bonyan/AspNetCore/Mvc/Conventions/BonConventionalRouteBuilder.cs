using System.Reflection;
using Bonyan.Layer.Application.Services;

namespace Bonyan.AspNetCore.Mvc.Conventions;

internal static class BonConventionalRouteBuilder
{
    private static readonly string[] ControllerPostfixes =
    {
        "AppService",
        "ApplicationService",
        "Service"
    };

    private static readonly IReadOnlyDictionary<string, string> HttpMethodPrefixes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["GetList"] = "GET",
            ["GetAll"] = "GET",
            ["Get"] = "GET",
            ["Detail"] = "GET",
            ["Paginated"] = "GET",
            ["Paginate"] = "GET",
            ["Find"] = "GET",
            ["Search"] = "GET",
            ["Put"] = "PUT",
            ["Update"] = "PUT",
            ["Delete"] = "DELETE",
            ["Remove"] = "DELETE",
            ["Create"] = "POST",
            ["Add"] = "POST",
            ["Insert"] = "POST",
            ["Post"] = "POST",
            ["Patch"] = "PATCH"
        };

    public static string GetControllerName(
        Type controllerType,
        BonConventionalControllerOptions options)
    {
        var attribute = BonConventionalControllerOptions.GetRemoteServiceAttribute(controllerType);
        var name = attribute?.Name;

        if (string.IsNullOrWhiteSpace(name))
        {
            name = controllerType.Name;
            foreach (var postfix in ControllerPostfixes)
            {
                if (name.EndsWith(postfix, StringComparison.Ordinal))
                {
                    name = name[..^postfix.Length];
                    break;
                }
            }
        }

        name = options.ControllerNameNormalizer?.Invoke(controllerType, name) ?? name;
        return ToKebabCase(name);
    }

    public static string SelectHttpMethod(MethodInfo method)
    {
        var overrideAttribute = method.GetCustomAttribute<BonRemoteActionAttribute>(true);
        if (!string.IsNullOrWhiteSpace(overrideAttribute?.HttpMethod))
        {
            return overrideAttribute.HttpMethod!.Trim().ToUpperInvariant();
        }

        var methodName = RemoveAsyncPostfix(method.Name);
        foreach (var prefix in HttpMethodPrefixes.Keys.OrderByDescending(x => x.Length))
        {
            if (methodName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return HttpMethodPrefixes[prefix];
            }
        }

        return "POST";
    }

    public static string Build(
        Type controllerType,
        MethodInfo method,
        string httpMethod,
        IReadOnlyList<string> routeParameterNames,
        BonConventionalControllerOptions options)
    {
        var controllerName = GetControllerName(controllerType, options);
        var serviceRoot = Join(options.ApiPrefix, options.RootPath, controllerName);
        var overrideAttribute = method.GetCustomAttribute<BonRemoteActionAttribute>(true);

        if (!string.IsNullOrWhiteSpace(overrideAttribute?.Route))
        {
            var route = overrideAttribute.Route!.Trim();
            if (route.StartsWith("~/", StringComparison.Ordinal))
            {
                return route[2..].TrimStart('/');
            }

            if (route.StartsWith("/", StringComparison.Ordinal))
            {
                return route.TrimStart('/');
            }

            return Join(serviceRoot, route);
        }

        var routeSegments = new List<string> { serviceRoot };
        if (routeParameterNames.Count > 0)
        {
            routeSegments.Add("{id}");
        }

        var actionName = GetActionName(method, httpMethod, options);
        if (!string.IsNullOrWhiteSpace(actionName))
        {
            routeSegments.Add(actionName);
        }

        for (var index = 1; index < routeParameterNames.Count; index++)
        {
            routeSegments.Add("{" + routeParameterNames[index] + "}");
        }

        return Join(routeSegments.ToArray());
    }

    public static bool IsSimpleType(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsPrimitive ||
               type.IsEnum ||
               type == typeof(string) ||
               type == typeof(decimal) ||
               type == typeof(Guid) ||
               type == typeof(DateTime) ||
               type == typeof(DateTimeOffset) ||
               type == typeof(DateOnly) ||
               type == typeof(TimeOnly) ||
               type == typeof(TimeSpan);
    }

    private static string GetActionName(
        MethodInfo method,
        string httpMethod,
        BonConventionalControllerOptions options)
    {
        var methodName = RemoveAsyncPostfix(method.Name);
        var actionName = methodName;

        foreach (var prefix in HttpMethodPrefixes.Keys.OrderByDescending(x => x.Length))
        {
            if (!methodName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(HttpMethodPrefixes[prefix], httpMethod, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            actionName = methodName[prefix.Length..];
            break;
        }

        if (methodName.Equals("Detail", StringComparison.OrdinalIgnoreCase) ||
            methodName.Equals("Paginated", StringComparison.OrdinalIgnoreCase) ||
            methodName.Equals("Paginate", StringComparison.OrdinalIgnoreCase))
        {
            actionName = string.Empty;
        }

        actionName = options.ActionNameNormalizer?.Invoke(method, actionName, httpMethod) ?? actionName;
        return ToKebabCase(actionName);
    }

    private static string RemoveAsyncPostfix(string value)
    {
        return value.EndsWith("Async", StringComparison.Ordinal)
            ? value[..^"Async".Length]
            : value;
    }

    private static string Join(params string[] segments)
    {
        return string.Join(
            "/",
            segments
                .Where(segment => !string.IsNullOrWhiteSpace(segment))
                .Select(segment => segment.Trim('/')));
    }

    private static string ToKebabCase(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var characters = new List<char>(value.Length + 8);
        for (var index = 0; index < value.Length; index++)
        {
            var current = value[index];
            if (current is '_' or ' ' or '.')
            {
                if (characters.Count > 0 && characters[^1] != '-')
                {
                    characters.Add('-');
                }

                continue;
            }

            if (char.IsUpper(current) &&
                index > 0 &&
                characters.Count > 0 &&
                characters[^1] != '-' &&
                (char.IsLower(value[index - 1]) ||
                 (index + 1 < value.Length && char.IsLower(value[index + 1]))))
            {
                characters.Add('-');
            }

            characters.Add(char.ToLowerInvariant(current));
        }

        return new string(characters.ToArray()).Trim('-');
    }
}
