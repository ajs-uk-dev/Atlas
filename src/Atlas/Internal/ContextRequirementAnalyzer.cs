namespace Atlas.Internal;

/// <summary>
/// Decides whether mapping a pair needs a <see cref="MappingContext"/>: true when any map reachable
/// from the pair through collection elements, dictionary keys and values, or included derived maps
/// preserves references. Members and constructor parameters of an object map are not followed: the
/// existing test DownPropagation_OuterNotFlagged_InnerFlagged_NoCacheActive asserts that an unflagged
/// outer map allocates no context.
/// </summary>
internal sealed class ContextRequirementAnalyzer(MapperRegistry registry)
{
    public bool Requires(TypePair root)
    {
        var visited = new HashSet<TypePair>();
        var pending = new Stack<TypePair>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var pair = pending.Pop();
            if (!visited.Add(pair)) continue;
            if (registry.GetTypeMap(pair) is { } typeMap)
            {
                if (typeMap.PreserveReferences) return true;
                foreach (var next in ReferencedPairs(typeMap)) pending.Push(next);
            }
            else if (IsCollectionPair(pair))
            {
                pending.Push(ElementPair(pair));
            }
        }
        return false;
    }

    private static IEnumerable<TypePair> ReferencedPairs(TypeMap typeMap)
    {
        if (typeMap.IsDynamic || (typeMap.SourceType.IsEnum && typeMap.DestinationType.IsEnum)) yield break;

        foreach (var derived in typeMap.IncludedDerived) yield return derived;
        if (typeMap.CustomConverter is not null) yield break;

        if (IsCollectionPair(typeMap.Pair))
        {
            yield return ElementPair(typeMap.Pair);
        }
        else if (ExecutionPlanBuilder.IsDictionary(typeMap.SourceType) && ExecutionPlanBuilder.IsDictionary(typeMap.DestinationType))
        {
            var (sourceArgs, destinationArgs) = (typeMap.SourceType.GetGenericArguments(), typeMap.DestinationType.GetGenericArguments());
            yield return new TypePair(sourceArgs[0], destinationArgs[0]);
            yield return new TypePair(sourceArgs[1], destinationArgs[1]);
        }
    }

    private static bool IsCollectionPair(TypePair pair) =>
        ExecutionPlanBuilder.IsCollection(pair.Source) && ExecutionPlanBuilder.IsCollection(pair.Destination);

    private static TypePair ElementPair(TypePair collectionPair) => new(
        ExecutionPlanBuilder.GetEnumerableElementType(collectionPair.Source) ?? typeof(object),
        ExecutionPlanBuilder.GetEnumerableElementType(collectionPair.Destination) ?? typeof(object));
}
