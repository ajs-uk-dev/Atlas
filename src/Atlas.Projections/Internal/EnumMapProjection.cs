using System.Linq.Expressions;
using Atlas.Internal;

namespace Atlas.Projections.Internal;

/// <summary>
/// Expresses an enum-to-enum conversion as a nested conditional that LINQ providers translate
/// (<c>CASE WHEN</c> in SQL). Per-value results come from <see cref="EnumResolver"/>, the same
/// source of truth the in-memory switch uses. A conditional cannot throw per value, so a map with
/// unresolved source values is not projectable. A source value outside the defined set projects to
/// the map's <c>WithFallback</c> value when one is configured, otherwise to the source's numeric
/// value cast to the destination enum, so the caller sees an undefined value rather than a
/// plausible wrong one. Nullable shapes of a registered pair (<c>E1?</c> or <c>E2?</c>) follow the
/// in-memory rule: they use the default by-value configuration and null gives <c>default</c>.
/// </summary>
internal static class EnumMapProjection
{
    public const string DiagnosticMember = "(enum map)";

    private static readonly EnumMapConfig DefaultConfig = new();

    public static bool IsEnumMap(TypeMap tm) => tm.SourceType.IsEnum && tm.DestinationType.IsEnum;

    public static bool IsNullableShape(MapperRegistry registry, Type from, Type to)
    {
        var fromCore = Nullable.GetUnderlyingType(from) ?? from;
        var toCore = Nullable.GetUnderlyingType(to) ?? to;
        return (fromCore != from || toCore != to)
            && fromCore.IsEnum
            && toCore.IsEnum
            && registry.GetTypeMap(new TypePair(fromCore, toCore)) is not null;
    }

    public static bool TryGetUnresolvedReason(TypeMap tm, out string? reason) =>
        TryGetUnresolvedReason(tm.SourceType, tm.DestinationType, tm.EnumConfig ?? DefaultConfig, out reason);

    public static bool TryGetUnresolvedReasonForShape(Type from, Type to, out string? reason) =>
        TryGetUnresolvedReason(
            Nullable.GetUnderlyingType(from) ?? from,
            Nullable.GetUnderlyingType(to) ?? to,
            DefaultConfig,
            out reason);

    public static Expression Build(TypeMap tm, Expression source)
    {
        if (tm.CustomConverter is not null)
            throw new AtlasProjectionException(new[]
            {
                new ProjectionDiagnostic(
                    tm.SourceType, tm.DestinationType, DiagnosticMember, ProjectionCompatibility.CustomConverterReason)
            });

        var config = tm.EnumConfig ?? DefaultConfig;
        ThrowIfUnresolved(tm.SourceType, tm.DestinationType, config);
        return BuildChain(tm.SourceType, tm.DestinationType, config, source);
    }

    public static Expression BuildForShape(Expression source, Type target)
    {
        var sourceCore = Nullable.GetUnderlyingType(source.Type) ?? source.Type;
        var targetCore = Nullable.GetUnderlyingType(target) ?? target;
        ThrowIfUnresolved(sourceCore, targetCore, DefaultConfig);

        var sourceIsNullable = sourceCore != source.Type;
        var value = sourceIsNullable ? Expression.Property(source, nameof(Nullable<int>.Value)) : source;
        Expression converted = BuildChain(sourceCore, targetCore, DefaultConfig, value);
        if (targetCore != target) converted = Expression.Convert(converted, target);

        return sourceIsNullable
            ? Expression.Condition(
                Expression.Property(source, nameof(Nullable<int>.HasValue)),
                converted,
                Expression.Default(target))
            : converted;
    }

    private static Expression BuildChain(Type sourceEnum, Type destinationEnum, EnumMapConfig config, Expression source)
    {
        Expression chain = config.HasFallback
            ? Expression.Constant(config.FallbackValue, destinationEnum)
            : Expression.Convert(source, destinationEnum);

        var resolved = ResolveAll(sourceEnum, destinationEnum, config);
        for (var i = resolved.Count - 1; i >= 0; i--)
        {
            var test = Expression.Equal(source, Expression.Constant(resolved[i].Source, sourceEnum));
            chain = Expression.Condition(
                test, Expression.Constant(resolved[i].Action.DestValue, destinationEnum), chain);
        }
        return chain;
    }

    private static void ThrowIfUnresolved(Type sourceEnum, Type destinationEnum, EnumMapConfig config)
    {
        if (TryGetUnresolvedReason(sourceEnum, destinationEnum, config, out var reason)) return;
        throw new AtlasProjectionException(new[]
        {
            new ProjectionDiagnostic(sourceEnum, destinationEnum, DiagnosticMember, reason!)
        });
    }

    private static bool TryGetUnresolvedReason(
        Type sourceEnum, Type destinationEnum, EnumMapConfig config, out string? reason)
    {
        var unresolved = ResolveAll(sourceEnum, destinationEnum, config)
            .Where(r => r.Action.Kind == EnumResolver.ActionKind.Throw)
            .Select(r => r.Source)
            .ToList();
        reason = unresolved.Count == 0
            ? null
            : $"enum map {sourceEnum.Name} -> {destinationEnum.Name} has no mapping for source value(s) " +
              $"[{string.Join(", ", unresolved)}] and a projection cannot throw per value. " +
              "Declare MapValue / Ignore for each, or WithFallback for a catch-all.";
        return reason is null;
    }

    private static List<(object Source, EnumResolver.ResolveAction Action)> ResolveAll(
        Type sourceEnum, Type destinationEnum, EnumMapConfig config) =>
        Enum.GetValues(sourceEnum)
            .Cast<object>()
            .Select(v => (v, EnumResolver.Resolve(v, config, sourceEnum, destinationEnum)))
            .ToList();
}
