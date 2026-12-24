namespace Atlas.Internal;

/// <summary>Maps a boxed source whose runtime type was resolved once for a destination type.</summary>
internal interface IObjectMapper<out TDestination>
{
    /// <summary>Maps <paramref name="source"/>, whose runtime type this mapper was resolved for, to a new destination.</summary>
    /// <exception cref="InvalidOperationException">No map covers the source type and destination.</exception>
    TDestination Map(object source);
}

internal sealed class ObjectMapper<TSource, TDestination>(MapperRegistry registry) : IObjectMapper<TDestination>
{
    private PairEntry? _entry;

    /// <inheritdoc cref="IObjectMapper{TDestination}.Map(object)" />
    public TDestination Map(object source)
    {
        var entry = Volatile.Read(ref _entry) ?? Resolve();
        return entry.AsMap<TSource, TDestination>()((TSource)source, entry.NeedsContext ? new MappingContext() : null);
    }

    private PairEntry Resolve()
    {
        var entry = registry.GetEntry<TSource, TDestination>();
        Volatile.Write(ref _entry, entry);
        return entry;
    }
}

/// <summary>
/// Chooses the registered source type for a boxed source: the runtime type itself, else its nearest
/// registered base type, else its most specific registered interface.
/// </summary>
internal static class ObjectMappers
{
    public static IObjectMapper<TDestination> Create<TDestination>(MapperRegistry registry, Type runtimeSourceType)
    {
        var sourceType = ResolveSourceType(registry, runtimeSourceType, typeof(TDestination));
        var mapperType = typeof(ObjectMapper<,>).MakeGenericType(sourceType, typeof(TDestination));
        return (IObjectMapper<TDestination>)Activator.CreateInstance(mapperType, registry)!;
    }

    private static Type ResolveSourceType(MapperRegistry registry, Type runtimeType, Type destinationType)
    {
        if (CanMapDirectly(registry, runtimeType, destinationType)) return runtimeType;

        for (var baseType = runtimeType.BaseType; baseType is not null; baseType = baseType.BaseType)
        {
            if (registry.GetTypeMap(new TypePair(baseType, destinationType)) is not null) return baseType;
        }

        var registered = runtimeType.GetInterfaces()
            .Where(i => registry.GetTypeMap(new TypePair(i, destinationType)) is not null)
            .ToList();
        return registered.FirstOrDefault(i => !registered.Any(other => other != i && i.IsAssignableFrom(other))) ?? runtimeType;
    }

    private static bool CanMapDirectly(MapperRegistry registry, Type sourceType, Type destinationType) =>
        registry.GetTypeMap(new TypePair(sourceType, destinationType)) is not null
        || (ExecutionPlanBuilder.IsCollection(sourceType) && ExecutionPlanBuilder.IsCollection(destinationType))
        || sourceType == destinationType;
}
