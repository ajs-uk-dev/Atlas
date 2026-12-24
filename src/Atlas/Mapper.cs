using Atlas.Internal;

namespace Atlas;

/// <summary>
/// Default <see cref="IMapper"/> implementation. Thin facade over <see cref="MapperRegistry"/>.
/// </summary>
internal sealed class Mapper : IMapper
{
    private readonly MapperRegistry _registry;

    public Mapper(MapperConfiguration configurationProvider, MapperRegistry registry)
    {
        ConfigurationProvider = configurationProvider;
        _registry = registry;
    }

    public MapperConfiguration ConfigurationProvider { get; }

    public TDestination Map<TSource, TDestination>(TSource source)
    {
        if (source is null) return default!;

        var entry = _registry.GetEntry<TSource, TDestination>();
        return entry.AsMap<TSource, TDestination>()(source, entry.NeedsContext ? new MappingContext() : null);
    }

    public TDestination Map<TDestination>(object source)
    {
        if (source is null) return default!;

        return _registry.GetObjectMapper<TDestination>(source.GetType()).Map(source);
    }

    public void Map<TSource, TDestination>(TSource source, TDestination destination)
    {
        if (source is null) return;
        if (destination is null) throw new ArgumentNullException(nameof(destination));

        var entry = _registry.GetUpdateEntry<TSource, TDestination>();
        entry.AsUpdate<TSource, TDestination>()(source, entry.NeedsContext ? new MappingContext() : null, destination);
    }
}
