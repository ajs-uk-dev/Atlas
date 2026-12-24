namespace Atlas.Internal;

/// <summary>
/// Asymmetric nullable conversions that <c>ExecutionPlanBuilder</c> emits as a plain conversion
/// and that <see cref="NumericConversions"/> does not cover (one side nullable, the other not).
/// </summary>
internal static class NullableConversions
{
    public static bool IsConvertible(Type source, Type destination) =>
        IsUnwrapConvertible(source, destination) || IsWrapConvertible(source, destination);

    public static bool IsUnwrapConvertible(Type source, Type destination)
    {
        var underlying = Nullable.GetUnderlyingType(source);
        if (underlying is null || Nullable.GetUnderlyingType(destination) is not null) return false;
        return underlying == destination || NumericConversions.HasImplicitConversion(underlying, destination);
    }

    public static bool IsWrapConvertible(Type source, Type destination)
    {
        var underlying = Nullable.GetUnderlyingType(destination);
        if (underlying is null || Nullable.GetUnderlyingType(source) is not null) return false;
        return source == underlying || NumericConversions.HasImplicitConversion(source, underlying);
    }
}
