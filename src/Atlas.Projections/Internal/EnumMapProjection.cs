using System.Linq.Expressions;
using Atlas.Internal;

namespace Atlas.Projections.Internal;

/// <summary>
/// Expresses a registered enum-to-enum <see cref="TypeMap"/> as a nested conditional that LINQ
/// providers translate (<c>CASE WHEN</c> in SQL). Per-value resolution comes from
/// <see cref="EnumResolver"/>, the same source of truth the in-memory switch uses.
/// A conditional cannot throw per value, so a map with unresolved source values is not projectable;
/// a source value outside the defined set takes the last defined value's mapping.
/// </summary>
internal static class EnumMapProjection
{
    public const string DiagnosticMember = "(enum map)";

    private static readonly EnumMapConfig DefaultConfig = new();

    public static bool IsEnumMap(TypeMap tm) => tm.SourceType.IsEnum && tm.DestinationType.IsEnum;

    public static bool TryGetUnresolvedReason(TypeMap tm, out string? reason)
    {
        var unresolved = ResolveAll(tm)
            .Where(r => r.Action.Kind == EnumResolver.ActionKind.Throw)
            .Select(r => r.Source)
            .ToList();
        reason = unresolved.Count == 0
            ? null
            : $"enum map {tm.SourceType.Name} -> {tm.DestinationType.Name} has no mapping for source value(s) " +
              $"[{string.Join(", ", unresolved)}] and a projection cannot throw per value. " +
              "Declare MapValue / Ignore for each, or WithFallback for a catch-all.";
        return reason is null;
    }

    public static Expression Build(TypeMap tm, Expression source)
    {
        if (!TryGetUnresolvedReason(tm, out var reason))
            throw new AtlasProjectionException(new[]
            {
                new ProjectionDiagnostic(tm.SourceType, tm.DestinationType, DiagnosticMember, reason!)
            });

        var resolved = ResolveAll(tm);
        if (resolved.Count == 0) return Expression.Default(tm.DestinationType);

        Expression chain = DestinationConstant(tm, resolved[^1].Action);
        for (var i = resolved.Count - 2; i >= 0; i--)
        {
            var test = Expression.Equal(source, Expression.Constant(resolved[i].Source, tm.SourceType));
            chain = Expression.Condition(test, DestinationConstant(tm, resolved[i].Action), chain);
        }
        return chain;
    }

    private static Expression DestinationConstant(TypeMap tm, EnumResolver.ResolveAction action) =>
        Expression.Constant(action.DestValue, tm.DestinationType);

    private static List<(object Source, EnumResolver.ResolveAction Action)> ResolveAll(TypeMap tm)
    {
        var config = tm.EnumConfig ?? DefaultConfig;
        return Enum.GetValues(tm.SourceType)
            .Cast<object>()
            .Select(v => (v, EnumResolver.Resolve(v, config, tm.SourceType, tm.DestinationType)))
            .ToList();
    }
}
