namespace Atlas.Internal;

/// <summary>
/// The cached mapping delegate of one type pair and what a caller must know before running it.
/// </summary>
internal sealed class PairEntry(Delegate mapping, bool needsContext, bool isIdentity)
{
    /// <summary>The compiled mapping or update delegate.</summary>
    public Delegate Mapping { get; } = mapping;

    /// <summary>True when a <see cref="MappingContext"/> must be allocated per top-level call.</summary>
    public bool NeedsContext { get; } = needsContext;

    /// <summary>True when the pair has no map and the source is returned unchanged.</summary>
    public bool IsIdentity { get; } = isIdentity;

    public Func<TSource, MappingContext?, TDestination> AsMap<TSource, TDestination>() =>
        (Func<TSource, MappingContext?, TDestination>)Mapping;

    public Action<TSource, MappingContext?, TDestination> AsUpdate<TSource, TDestination>() =>
        (Action<TSource, MappingContext?, TDestination>)Mapping;
}
