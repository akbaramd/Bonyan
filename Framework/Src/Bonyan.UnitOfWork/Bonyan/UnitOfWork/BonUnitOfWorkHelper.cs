using System.Reflection;

namespace Bonyan.UnitOfWork;

/// <summary>Resolves explicit method/type policies before applying marker-based conventions.</summary>
public static class BonUnitOfWorkHelper
{
    public static bool IsUnitOfWorkType(TypeInfo implementationType)
    {
        ArgumentNullException.ThrowIfNull(implementationType);
        return typeof(IBonUnitOfWorkEnabled).IsAssignableFrom(implementationType) ||
            implementationType.IsDefined(typeof(BonUnitOfWorkAttribute), true) ||
            implementationType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Any(method => method.IsDefined(typeof(BonUnitOfWorkAttribute), true)) ||
            implementationType.ImplementedInterfaces.Any(contract =>
                contract.IsDefined(typeof(BonUnitOfWorkAttribute), true) ||
                contract.GetMethods().Any(method => method.IsDefined(typeof(BonUnitOfWorkAttribute), true)));
    }

    public static bool IsUnitOfWorkMethod(MethodInfo methodInfo, out BonUnitOfWorkAttribute? unitOfWorkAttribute)
        => IsUnitOfWorkMethod(methodInfo, methodInfo.DeclaringType, out unitOfWorkAttribute);

    public static bool IsUnitOfWorkMethod(MethodInfo methodInfo, Type? implementationType, out BonUnitOfWorkAttribute? unitOfWorkAttribute)
    {
        ArgumentNullException.ThrowIfNull(methodInfo);
        unitOfWorkAttribute = GetUnitOfWorkAttributeOrNull(methodInfo, implementationType);
        if (unitOfWorkAttribute is not null) return !unitOfWorkAttribute.IsDisabled;
        return !methodInfo.IsSpecialName && !methodInfo.IsStatic && methodInfo.IsPublic &&
            implementationType is not null && typeof(IBonUnitOfWorkEnabled).IsAssignableFrom(implementationType);
    }

    public static BonUnitOfWorkAttribute? GetUnitOfWorkAttributeOrNull(MethodInfo methodInfo)
        => GetUnitOfWorkAttributeOrNull(methodInfo, methodInfo.DeclaringType);

    private static BonUnitOfWorkAttribute? GetUnitOfWorkAttributeOrNull(MethodInfo method, Type? implementationType)
    {
        var explicitPolicy = method.GetCustomAttribute<BonUnitOfWorkAttribute>(true);
        if (explicitPolicy is not null) return explicitPolicy;
        if (implementationType is null) return null;

        var interfacePolicies = new List<BonUnitOfWorkAttribute>();
        if (!implementationType.IsInterface && !implementationType.ContainsGenericParameters)
        {
            foreach (var contract in implementationType.GetInterfaces())
            {
                var map = implementationType.GetInterfaceMap(contract);
                for (var index = 0; index < map.TargetMethods.Length; index++)
                {
                    if (map.TargetMethods[index] != method &&
                        map.TargetMethods[index].GetBaseDefinition() != method.GetBaseDefinition())
                        continue;

                    var policy = map.InterfaceMethods[index].GetCustomAttribute<BonUnitOfWorkAttribute>(true)
                        ?? contract.GetCustomAttribute<BonUnitOfWorkAttribute>(true);
                    if (policy is not null) interfacePolicies.Add(policy);
                }
            }
        }

        // A concrete method takes precedence, then its contract, then the class default.
        if (interfacePolicies.Count > 1)
        {
            var first = interfacePolicies[0];
            if (interfacePolicies.Any(policy => policy.IsDisabled != first.IsDisabled ||
                policy.IsTransactional != first.IsTransactional || policy.Timeout != first.Timeout ||
                policy.IsolationLevel != first.IsolationLevel || policy.RequiresNew != first.RequiresNew ||
                policy.AllowMultipleTransactions != first.AllowMultipleTransactions))
                throw new InvalidOperationException($"Conflicting unit-of-work policies on {method.Name}. Declare an explicit implementation policy.");
        }

        return interfacePolicies.FirstOrDefault()
            ?? implementationType.GetCustomAttribute<BonUnitOfWorkAttribute>(true);
    }
}
