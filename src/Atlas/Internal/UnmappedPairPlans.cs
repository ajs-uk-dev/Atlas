using System.Runtime.CompilerServices;

namespace Atlas.Internal;

/// <summary>
/// Plans for pairs with no registered map: element-wise collection mapping, or returning the
/// source unchanged when both sides are the same type.
/// </summary>
internal static class UnmappedPairPlans
{
    /// <returns>The entry for the pair, or <c>null</c> when the pair cannot be mapped without a registered map.</returns>
    public static PairEntry? TryCreate<TSource, TDestination>(MapperRegistry registry, bool needsContext)
    {
        if (ExecutionPlanBuilder.IsCollection(typeof(TSource)) && ExecutionPlanBuilder.IsCollection(typeof(TDestination)))
        {
            var lambda = ExecutionPlanBuilder.BuildCollectionLambda(typeof(TSource), typeof(TDestination), registry);
            return new PairEntry(lambda.Compile(), needsContext, isIdentity: false);
        }

        if (typeof(TSource) != typeof(TDestination)) return null;

        Func<TSource, MappingContext?, TDestination> identity = static (source, _) => Unsafe.As<TSource, TDestination>(ref source);
        return new PairEntry(identity, needsContext: false, isIdentity: true);
    }
}
