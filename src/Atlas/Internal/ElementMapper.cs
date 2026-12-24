namespace Atlas.Internal;

/// <summary>
/// Maps the elements of one collection call: resolves the element pair once, then maps each item
/// without a lookup. A missing map only throws when a non-null item needs it.
/// </summary>
internal readonly struct ElementMapper<TSource, TDestination>
{
    private readonly MapperRegistry _registry;
    private readonly PairEntry? _entry;
    private readonly Func<TSource, MappingContext?, TDestination>? _map;

    public ElementMapper(MapperRegistry registry)
    {
        _registry = registry;
        _entry = registry.TryGetEntry<TSource, TDestination>();
        _map = _entry?.AsMap<TSource, TDestination>();
    }

    /// <summary>True when items are copied unchanged.</summary>
    public bool IsIdentity => _entry is { IsIdentity: true };

    public TDestination Map(TSource item, MappingContext? ctx)
    {
        if (item is null) return default!;
        var map = _map ?? _registry.GetEntry<TSource, TDestination>().AsMap<TSource, TDestination>();
        return map(item, ctx);
    }
}
