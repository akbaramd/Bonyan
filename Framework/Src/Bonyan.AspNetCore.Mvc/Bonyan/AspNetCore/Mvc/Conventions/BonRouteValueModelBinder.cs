using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Bonyan.AspNetCore.Mvc.Conventions;

/// <summary>
/// Converts a scalar route value to primitive keys and strongly-typed business IDs.
/// </summary>
internal sealed class BonRouteValueModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        ArgumentNullException.ThrowIfNull(bindingContext);

        var valueProviderResult = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        if (valueProviderResult == ValueProviderResult.None)
        {
            return Task.CompletedTask;
        }

        bindingContext.ModelState.SetModelValue(bindingContext.ModelName, valueProviderResult);
        var text = valueProviderResult.FirstValue;
        if (string.IsNullOrWhiteSpace(text))
        {
            return Task.CompletedTask;
        }

        try
        {
            var model = ConvertRouteValue(text, bindingContext.ModelType);
            bindingContext.Result = ModelBindingResult.Success(model);
        }
        catch (Exception exception)
        {
            var error = exception is TargetInvocationException { InnerException: not null }
                ? exception.InnerException
                : exception;
            bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, error, bindingContext.ModelMetadata);
        }

        return Task.CompletedTask;
    }

    private static object? ConvertRouteValue(string value, Type modelType)
    {
        var targetType = Nullable.GetUnderlyingType(modelType) ?? modelType;

        var fromString = targetType.GetMethod(
            "FromString",
            BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy,
            binder: null,
            types: new[] { typeof(string) },
            modifiers: null);
        if (fromString != null && targetType.IsAssignableFrom(fromString.ReturnType))
        {
            return fromString.Invoke(null, new object[] { value });
        }

        var fromValue = targetType
            .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
            .FirstOrDefault(method =>
                method.Name == "FromValue" &&
                method.GetParameters().Length == 1 &&
                targetType.IsAssignableFrom(method.ReturnType));
        if (fromValue != null)
        {
            var keyType = fromValue.GetParameters()[0].ParameterType;
            return fromValue.Invoke(null, new[] { ConvertScalar(value, keyType) });
        }

        return ConvertScalar(value, targetType);
    }

    private static object? ConvertScalar(string value, Type targetType)
    {
        if (targetType == typeof(string))
        {
            return value;
        }

        if (targetType.IsEnum)
        {
            return Enum.Parse(targetType, value, ignoreCase: true);
        }

        var converter = TypeDescriptor.GetConverter(targetType);
        if (converter.CanConvertFrom(typeof(string)))
        {
            return converter.ConvertFrom(null, CultureInfo.InvariantCulture, value);
        }

        return Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture);
    }
}
