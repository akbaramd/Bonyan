using System.ComponentModel;
using System.Globalization;
using System.Reflection;

namespace Bonyan.Domain.ValueObjects;

/// <summary>Converts a concrete business identifier using the converter for its scalar key.</summary>
public sealed class BonBusinessIdTypeConverter : TypeConverter
{
    private readonly Type _targetType;
    private readonly TypeConverter _keyConverter;
    private readonly MethodInfo _factory;
    private readonly PropertyInfo _value;

    // TypeDescriptor supplies the concrete attributed type to this constructor.
    public BonBusinessIdTypeConverter(Type targetType)
    {
        ArgumentNullException.ThrowIfNull(targetType);
        _targetType = targetType;
        var current = targetType;
        while (current is not null &&
               (!current.IsGenericType || current.GetGenericTypeDefinition() != typeof(BonBusinessId<,>)))
            current = current.BaseType;

        if (current is null || targetType.IsAbstract || current.GetGenericArguments()[0] != targetType)
            throw new ArgumentException("A concrete, self-typed business identifier is required.", nameof(targetType));

        var keyType = current.GetGenericArguments()[1];
        _keyConverter = TypeDescriptor.GetConverter(keyType);
        _factory = current.GetMethod("FromValue", BindingFlags.Public | BindingFlags.Static, [keyType])!;
        _value = current.GetProperty("Value")!;
    }

    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
        => sourceType == typeof(string) && _keyConverter.CanConvertFrom(sourceType) ||
           base.CanConvertFrom(context, sourceType);

    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
        => destinationType == typeof(string) && _keyConverter.CanConvertTo(destinationType) ||
           base.CanConvertTo(context, destinationType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is not string text)
            return base.ConvertFrom(context, culture, value);

        try
        {
            var key = _keyConverter.ConvertFrom(null, culture ?? CultureInfo.InvariantCulture, text);
            return _factory.Invoke(null, [key]);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is ArgumentException failure)
        {
            throw new FormatException($"Invalid {_targetType.Name} identifier.", failure);
        }
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
        => destinationType == typeof(string) && value is not null && _targetType.IsInstanceOfType(value)
            ? _keyConverter.ConvertTo(null, culture ?? CultureInfo.InvariantCulture, _value.GetValue(value), destinationType)
            : base.ConvertTo(context, culture, value, destinationType);
}
