using System.Linq.Expressions;

namespace Atlas.Internal;

/// <summary>
/// Property-level enum conversion layer (§7.3 spec). Used by <c>ConventionEngine</c> for
/// compatibility checks and by <c>ExecutionPlanBuilder.ConvertOrMap</c> to emit the
/// expression for a single-property conversion. Does NOT handle registered
/// <c>CreateMap&lt;E1, E2&gt;()</c> typemaps — those go through <c>ExecutionPlanBuilder.Build</c>.
/// </summary>
internal static class EnumConversions
{
    private static readonly System.Reflection.ConstructorInfo AtlasMappingExceptionCtor =
        typeof(AtlasMappingException).GetConstructor(new[] { typeof(string) })!;

    private static readonly EnumMapConfig DefaultEnumConfig = new();

    private static readonly System.Reflection.MethodInfo StringConcat3Method =
        typeof(string).GetMethod(nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) })!;

    public static bool HasImplicitConversion(Type srcType, Type dstType)
    {
        var srcCore = Nullable.GetUnderlyingType(srcType) ?? srcType;
        var dstCore = Nullable.GetUnderlyingType(dstType) ?? dstType;

        if (srcCore.IsEnum && dstCore.IsEnum) return true;
        if (srcCore.IsEnum && dstCore == typeof(string)) return true;
        if (srcCore == typeof(string) && dstCore.IsEnum) return true;
        if (srcCore.IsEnum && dstCore == Enum.GetUnderlyingType(srcCore)) return true;
        if (dstCore.IsEnum && srcCore == Enum.GetUnderlyingType(dstCore)) return true;
        return false;
    }

    public static Expression BuildConversion(
        Expression srcExpr,
        Type dstType,
        StringToEnumCache cache)
    {
        var srcType = srcExpr.Type;
        var srcCore = Nullable.GetUnderlyingType(srcType) ?? srcType;
        var dstCore = Nullable.GetUnderlyingType(dstType) ?? dstType;

        // Both enums (possibly with nullable wrapping) — build a switch like BuildEnumLambda's body.
        if (srcCore.IsEnum && dstCore.IsEnum)
            return BuildEnumToEnum(srcExpr, srcCore, dstType, dstCore);

        if (srcCore.IsEnum && dstCore == typeof(string))
            return BuildEnumToString(srcExpr, srcCore);

        if (srcCore == typeof(string) && dstCore.IsEnum)
            return BuildStringToEnum(srcExpr, dstType, dstCore, cache);

        // Underlying-numeric conversions — straight cast.
        return Expression.Convert(srcExpr, dstType);
    }

    private static Expression BuildEnumToEnum(Expression srcExpr, Type srcEnum, Type dstFullType, Type dstEnum)
    {
        // Build a switch expression for all defined source values, default ByValue, no overrides.
        var cfg = DefaultEnumConfig;   // defaults: ByValue, no overrides

        var srcParam = Expression.Parameter(srcEnum, "_src");
        var cases = new List<SwitchCase>();
        foreach (var definedSrc in Enum.GetValues(srcEnum))
        {
            var action = EnumResolver.Resolve(definedSrc, cfg, srcEnum, dstEnum);
            Expression caseBody = action.Kind switch
            {
                EnumResolver.ActionKind.Hit =>
                    Expression.Constant(action.DestValue, dstEnum),
                EnumResolver.ActionKind.Throw =>
                    Expression.Throw(
                        Expression.New(
                            AtlasMappingExceptionCtor,
                            Expression.Constant(action.Reason)),
                        dstEnum),
                _ => throw new InvalidOperationException("Unreachable"),
            };
            cases.Add(Expression.SwitchCase(caseBody, Expression.Constant(definedSrc, srcEnum)));
        }
        var defaultBody = Expression.Throw(
            Expression.New(
                AtlasMappingExceptionCtor,
                Expression.Constant($"Source value is not defined on {srcEnum.Name}.")),
            dstEnum);

        var switchExpr = Expression.Switch(srcParam, defaultBody, cases.ToArray());
        var lambda = Expression.Lambda(switchExpr, srcParam);

        // Handle nullable source: if src.HasValue, convert; else return default(dstFullType).
        var srcIsNullable = Nullable.GetUnderlyingType(srcExpr.Type) is not null;
        if (srcIsNullable)
        {
            var hasValue = Expression.Property(srcExpr, "HasValue");
            var srcValue = Expression.Property(srcExpr, "Value");   // typed as srcEnum
            var converted = Expression.Invoke(lambda, srcValue);
            // Wrap in Nullable<dstEnum> if dstFullType is nullable
            var convertedWrapped = Nullable.GetUnderlyingType(dstFullType) is not null
                ? (Expression)Expression.Convert(converted, dstFullType)
                : converted;
            return Expression.Condition(hasValue, convertedWrapped, Expression.Default(dstFullType));
        }

        var invoked = Expression.Invoke(lambda, srcExpr);
        if (Nullable.GetUnderlyingType(dstFullType) is not null)
            return Expression.Convert(invoked, dstFullType);
        return invoked;
    }

    private static Expression BuildEnumToString(Expression srcExpr, Type srcEnum)
    {
        if (Nullable.GetUnderlyingType(srcExpr.Type) is null)
            return BuildNameSwitch(srcExpr, srcEnum);

        var input = Expression.Variable(srcExpr.Type, "input");
        return Expression.Block(
            typeof(string),
            [input],
            Expression.Assign(input, srcExpr),
            Expression.Condition(
                Expression.Property(input, nameof(Nullable<int>.HasValue)),
                BuildNameSwitch(Expression.Property(input, nameof(Nullable<int>.Value)), srcEnum),
                Expression.Constant(null, typeof(string))));
    }

    private static Expression BuildNameSwitch(Expression value, Type enumType)
    {
        var cases = Enum.GetValues(enumType).Cast<object>().Distinct().Select(defined =>
            Expression.SwitchCase(
                Expression.Constant(Enum.GetName(enumType, defined), typeof(string)),
                Expression.Constant(defined, enumType)));
        return Expression.Switch(typeof(string), value, Expression.Constant(null, typeof(string)), null, cases);
    }

    private static Expression BuildStringToEnum(Expression srcExpr, Type dstFullType, Type dstEnum, StringToEnumCache cache)
    {
        var text = Expression.Variable(typeof(string), "text");
        var parsed = Expression.Variable(dstEnum, "parsed");
        Expression onHit = Nullable.GetUnderlyingType(dstFullType) is null ? parsed : Expression.Convert(parsed, dstFullType);
        var lookup = Expression.Condition(
            BuildNameLookup(cache.GetOrCreateTypedForType(dstEnum), text, parsed),
            onHit,
            BuildMismatchThrow(text, dstEnum, dstFullType));

        return Expression.Block(
            dstFullType,
            [text, parsed],
            Expression.Assign(text, srcExpr),
            Expression.Condition(
                Expression.ReferenceEqual(text, Expression.Constant(null, typeof(string))),
                BuildNullStringResult(dstEnum, dstFullType),
                lookup));
    }

    private static Expression BuildNameLookup(object names, Expression text, Expression parsed)
    {
        var namesType = names.GetType();
        return Expression.Call(
            Expression.Constant(names, namesType),
            namesType.GetMethod(nameof(Dictionary<string, object>.TryGetValue))!,
            text,
            parsed);
    }

    private static Expression BuildNullStringResult(Type dstEnum, Type dstFullType) =>
        Nullable.GetUnderlyingType(dstFullType) is not null
            ? Expression.Default(dstFullType)
            : Expression.Throw(
                Expression.New(
                    AtlasMappingExceptionCtor,
                    Expression.Constant($"Cannot map null string to enum type {dstEnum.Name}.")),
                dstFullType);

    private static Expression BuildMismatchThrow(Expression text, Type dstEnum, Type dstFullType) =>
        Expression.Throw(
            Expression.New(
                AtlasMappingExceptionCtor,
                Expression.Call(
                    StringConcat3Method,
                    Expression.Constant("String value '"),
                    text,
                    Expression.Constant($"' does not match any defined name of {dstEnum.Name}."))),
            dstFullType);
}
