namespace Atlas.Internal;

/// <summary>
/// Embedded in a compiled plan for one nested pair: resolves the pair's delegate on first use
/// and keeps it, so later calls skip the registry.
/// </summary>
internal sealed class PairHandle<TSource, TDestination>(MapperRegistry registry)
{
    private Func<TSource, MappingContext?, TDestination>? _map;

    public TDestination Invoke(TSource source, MappingContext? ctx)
    {
        if (source is null) return default!;
        var map = Volatile.Read(ref _map) ?? Resolve();
        return map(source, ctx);
    }

    private Func<TSource, MappingContext?, TDestination> Resolve()
    {
        var map = registry.GetEntry<TSource, TDestination>().AsMap<TSource, TDestination>();
        Volatile.Write(ref _map, map);
        return map;
    }
}

internal static class PairHandle
{
    public const string InvokeMethodName = nameof(PairHandle<object, object>.Invoke);

    /// <summary>Creates the handle for the closed pair and returns it with its <c>Invoke</c> method.</summary>
    public static (object Handle, System.Reflection.MethodInfo Invoke) Create(
        MapperRegistry registry,
        Type sourceType,
        Type destinationType)
    {
        var handleType = typeof(PairHandle<,>).MakeGenericType(sourceType, destinationType);
        return (Activator.CreateInstance(handleType, registry)!, handleType.GetMethod(InvokeMethodName)!);
    }
}
