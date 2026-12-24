using System.Collections.Frozen;
using System.Globalization;
using System.Numerics;

namespace Atlas.Internal;

/// <summary>
/// Converts the values found in a dynamic dictionary to a property type. Every conversion and parse
/// uses <see cref="CultureInfo.InvariantCulture"/>. The type pair is checked before converting, so a
/// value that cannot be converted returns false and no exception is used to find that out.
/// </summary>
internal static class DynamicValueConverter
{
    private delegate bool TryParseValue(string text, out object? result);

    private static readonly CultureInfo _culture = CultureInfo.InvariantCulture;

    private static readonly FrozenDictionary<Type, TryParseValue> _parsers = new Dictionary<Type, TryParseValue>
    {
        [typeof(bool)] = Parser<bool>(),
        [typeof(char)] = TryParseChar,
        [typeof(sbyte)] = NumberParser<sbyte>(NumberStyles.Integer),
        [typeof(byte)] = NumberParser<byte>(NumberStyles.Integer),
        [typeof(short)] = NumberParser<short>(NumberStyles.Integer),
        [typeof(ushort)] = NumberParser<ushort>(NumberStyles.Integer),
        [typeof(int)] = NumberParser<int>(NumberStyles.Integer),
        [typeof(uint)] = NumberParser<uint>(NumberStyles.Integer),
        [typeof(long)] = NumberParser<long>(NumberStyles.Integer),
        [typeof(ulong)] = NumberParser<ulong>(NumberStyles.Integer),
        [typeof(float)] = NumberParser<float>(NumberStyles.Float | NumberStyles.AllowThousands),
        [typeof(double)] = NumberParser<double>(NumberStyles.Float | NumberStyles.AllowThousands),
        [typeof(decimal)] = NumberParser<decimal>(NumberStyles.Number),
        [typeof(Guid)] = Parser<Guid>(),
        [typeof(DateTime)] = Parser<DateTime>(),
        [typeof(DateTimeOffset)] = Parser<DateTimeOffset>(),
        [typeof(TimeSpan)] = Parser<TimeSpan>(),
        [typeof(DateOnly)] = Parser<DateOnly>(),
        [typeof(TimeOnly)] = Parser<TimeOnly>(),
    }.ToFrozenDictionary();

    /// <summary>
    /// Converts <paramref name="value"/> to <paramref name="destinationType"/> (or its underlying type
    /// when nullable). Returns false when no conversion applies or the value does not fit.
    /// </summary>
    internal static bool TryConvert(object value, Type destinationType, out object? result)
    {
        var target = Nullable.GetUnderlyingType(destinationType) ?? destinationType;
        if (target.IsEnum) return TryConvertToEnum(value, target, out result);
        if (value is string text) return TryParse(text, target, out result);
        return TryConvertConvertible(value, target, out result);
    }

    private static bool TryConvertToEnum(object value, Type enumType, out object? result)
    {
        if (value is string text)
        {
            var parsed = Enum.TryParse(enumType, text, ignoreCase: true, out var named);
            result = named;
            return parsed;
        }

        if (!value.GetType().IsEnum && IsIntegral(Type.GetTypeCode(value.GetType())))
        {
            result = Enum.ToObject(enumType, value);
            return true;
        }

        result = null;
        return false;
    }

    private static bool TryParse(string text, Type target, out object? result)
    {
        if (target == typeof(string))
        {
            result = text;
            return true;
        }

        if (_parsers.TryGetValue(target, out var parser)) return parser(text, out result);

        result = null;
        return false;
    }

    private static bool TryConvertConvertible(object value, Type target, out object? result)
    {
        result = null;
        if (value is not IConvertible) return false;

        var from = Type.GetTypeCode(value.GetType());
        var to = Type.GetTypeCode(target);
        if (from is TypeCode.Object or TypeCode.DBNull) return TryConvertOpaque(value, target, to, out result);
        return IsSupported(from, to) && TryChangeType(value, target, out result);
    }

    private static bool TryConvertOpaque(object value, Type target, TypeCode to, out object? result)
    {
        result = null;
        var isConvertibleTarget = to is >= TypeCode.Boolean and <= TypeCode.Decimal or TypeCode.String;
        if (!isConvertibleTarget) return false;

        try
        {
            result = Convert.ChangeType(value, target, _culture);
            return true;
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        {
            return false;
        }
    }

    private static bool TryChangeType(object value, Type target, out object? result)
    {
        try
        {
            result = Convert.ChangeType(value, target, _culture);
            return true;
        }
        catch (OverflowException)
        {
            result = null;
            return false;
        }
    }

    private static bool IsSupported(TypeCode from, TypeCode to)
    {
        if (to == TypeCode.String) return true;
        if (to == TypeCode.Boolean) return from == TypeCode.Boolean || IsNumeric(from);
        if (to == TypeCode.Char) return from == TypeCode.Char || IsIntegral(from);
        if (IsIntegral(to)) return from is TypeCode.Boolean or TypeCode.Char || IsNumeric(from);
        if (IsNumeric(to)) return from == TypeCode.Boolean || IsNumeric(from);
        return false;
    }

    private static bool IsIntegral(TypeCode code) => code is >= TypeCode.SByte and <= TypeCode.UInt64;

    private static bool IsNumeric(TypeCode code) => code is >= TypeCode.SByte and <= TypeCode.Decimal;

    private static bool TryParseChar(string text, out object? result)
    {
        var single = text.Length == 1;
        result = single ? text[0] : null;
        return single;
    }

    private static TryParseValue Parser<T>() where T : IParsable<T>
        => (string text, out object? result) =>
        {
            var parsed = T.TryParse(text, _culture, out var value);
            result = parsed ? value : null;
            return parsed;
        };

    private static TryParseValue NumberParser<T>(NumberStyles styles) where T : INumberBase<T>
        => (string text, out object? result) =>
        {
            var parsed = T.TryParse(text, styles, _culture, out var value);
            result = parsed ? value : null;
            return parsed;
        };
}
