using System.Collections.Concurrent;
using System.Reflection;

namespace Atlas.Internal;

/// <summary>
/// Calls <see cref="MappingInvoker.Invoke{TSource, TDestination}"/> for a pair of types known only at
/// run time, through delegates closed once per pair and cached for the life of the process.
/// Errors thrown by the mapping reach the caller unchanged.
/// </summary>
internal static class DynamicDispatch
{
    private delegate object? BoxedInvoke(MapperRegistry registry, object source, MappingContext? ctx);

    private static readonly MethodInfo _openBoxedInvoke = typeof(DynamicDispatch)
        .GetMethod(nameof(InvokeBoxed), BindingFlags.NonPublic | BindingFlags.Static)!;

    private static readonly ConcurrentDictionary<TypePair, BoxedInvoke> _delegates = new();

    internal static object? Invoke(
        Type sourceType,
        Type destinationType,
        MapperRegistry registry,
        object source,
        MappingContext? ctx)
        => Resolve(new TypePair(sourceType, destinationType))(registry, source, ctx);

    private static BoxedInvoke Resolve(TypePair pair)
        => _delegates.GetOrAdd(pair, static p => _openBoxedInvoke
            .MakeGenericMethod(p.Source, p.Destination)
            .CreateDelegate<BoxedInvoke>());

    private static object? InvokeBoxed<TSource, TDestination>(MapperRegistry registry, object source, MappingContext? ctx)
        => MappingInvoker.Invoke<TSource, TDestination>(registry, (TSource)source, ctx);
}
