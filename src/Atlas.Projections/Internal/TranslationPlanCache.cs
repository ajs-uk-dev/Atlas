using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Atlas.Internal;

namespace Atlas.Projections.Internal;

/// <summary>
/// Per-<see cref="MapperConfiguration"/> cache of translated lambdas. Keyed weakly on the
/// destination lambda's reference identity, then on the <see cref="TypePair"/>: lambdas held in
/// <c>static readonly Expression&lt;&gt;</c> fields keep hitting the cache, while inline lambdas
/// and the variables they capture stay collectable. See design §4.3 / §6.4.
/// </summary>
internal sealed class TranslationPlanCache
{
    private readonly ConditionalWeakTable<LambdaExpression, ConcurrentDictionary<TypePair, LambdaExpression>> _cache = new();

    public LambdaExpression GetOrTranslate(
        TypePair pair,
        LambdaExpression destLambda,
        Func<LambdaExpression> factory)
    {
        ArgumentNullException.ThrowIfNull(destLambda);
        ArgumentNullException.ThrowIfNull(factory);

        var perLambda = _cache.GetOrCreateValue(destLambda);
        return perLambda.GetOrAdd(pair, _ => factory());
    }
}

/// <summary>
/// Binds one <see cref="TranslationPlanCache"/> instance per <see cref="MapperConfiguration"/>
/// without contaminating the v1 core type. Bound via <see cref="ConditionalWeakTable{TKey,TValue}"/>
/// so cache lifetime tracks the configuration's lifetime.
/// </summary>
internal static class TranslationPlanCacheRegistry
{
    private static readonly ConditionalWeakTable<MapperConfiguration, TranslationPlanCache> _table = new();

    public static TranslationPlanCache For(MapperConfiguration config) =>
        _table.GetValue(config, _ => new TranslationPlanCache());
}
