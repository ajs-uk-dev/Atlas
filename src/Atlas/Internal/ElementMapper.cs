namespace Atlas.Internal;

/// <summary>
/// Maps the elements of one collection call. Nothing is resolved or compiled for the element pair
/// until a non-null item needs it, and then only once per call.
/// </summary>
internal struct ElementMapper<TSource, TDestination>(MapperRegistry registry)
{
    private Func<TSource, MappingContext?, TDestination>? _map;

    /// <summary>True when items are copied unchanged.</summary>
    public bool IsIdentity { get; } = registry.IsIdentityPair<TSource, TDestination>();

    public TDestination Map(TSource item, MappingContext? ctx)
    {
        if (item is null) return default!;
        _map ??= registry.GetEntry<TSource, TDestination>().AsMap<TSource, TDestination>();
        return _map(item, ctx);
    }
}
