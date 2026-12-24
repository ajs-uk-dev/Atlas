using System.Linq.Expressions;
using Atlas.Internal;

namespace Atlas.Projections.Internal;

/// <summary>
/// Single source of truth for the scalar conversions a projection can express as LINQ nodes:
/// identity, assignable, implicit numeric, and one-sided nullable wrapping or unwrapping.
/// Unwrapping a nullable source into a non-nullable target yields <c>default(T)</c> for null.
/// </summary>
internal static class ScalarConversion
{
    public static bool IsSupported(Type from, Type to)
    {
        if (from == to || to.IsAssignableFrom(from)) return true;
        if (NumericConversions.HasImplicitConversion(from, to)) return true;

        var fromCore = Nullable.GetUnderlyingType(from);
        var toCore = Nullable.GetUnderlyingType(to);
        if (fromCore is not null && toCore is null) return IsSupported(fromCore, to);
        if (fromCore is null && toCore is not null) return IsSupported(from, toCore);
        return false;
    }

    public static Expression? TryConvert(Expression source, Type target)
    {
        if (source.Type == target) return source;
        if (!IsSupported(source.Type, target)) return null;

        var sourceCore = Nullable.GetUnderlyingType(source.Type);
        var isUnwrap = sourceCore is not null
            && Nullable.GetUnderlyingType(target) is null
            && !target.IsAssignableFrom(source.Type)
            && !NumericConversions.HasImplicitConversion(source.Type, target);
        if (!isUnwrap) return Expression.Convert(source, target);

        var unwrapped = Expression.Coalesce(source, Expression.Default(sourceCore!));
        return unwrapped.Type == target ? unwrapped : Expression.Convert(unwrapped, target);
    }
}
