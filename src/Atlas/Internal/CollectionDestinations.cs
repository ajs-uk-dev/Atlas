using System.Linq.Expressions;
using System.Reflection;

namespace Atlas.Internal;

/// <summary>
/// Decides which collection types the mapper can build and emits the expression that builds them
/// from an element-wise mapped list.
/// </summary>
internal static class CollectionDestinations
{
    private enum DestinationKind { Array, List, Set, Constructed }

    private readonly record struct DestinationPlan(DestinationKind Kind, Type Element, ConstructorInfo? Constructor);

    /// <summary>
    /// Whether a collection of <paramref name="destinationType"/> can be built by the mapper: a
    /// one-dimensional array, a type a <c>List&lt;T&gt;</c> is assignable to, <c>ISet&lt;T&gt;</c>,
    /// <c>IReadOnlySet&lt;T&gt;</c>, or a concrete type with a public constructor taking
    /// <c>IEnumerable&lt;T&gt;</c>.
    /// </summary>
    public static bool CanBuild(Type destinationType) => Plan(destinationType) is not null;

    /// <summary>The message of the <see cref="AtlasMappingException"/> raised for an unsupported pair.</summary>
    public static string UnsupportedMessage(Type sourceType, Type destinationType) =>
        $"Cannot map collection {sourceType} to {destinationType}: the destination is not a supported collection type. " +
        "Supported destinations are one-dimensional arrays, List<T> and the interfaces it implements, ISet<T>, " +
        "IReadOnlySet<T>, and concrete collections with a public constructor taking IEnumerable<T>.";

    /// <summary>
    /// Emits the expression mapping <paramref name="source"/> element by element and building
    /// <paramref name="destinationType"/> from the result.
    /// </summary>
    /// <exception cref="AtlasMappingException">Either side is not a supported collection type.</exception>
    public static Expression BuildMapping(
        Expression source,
        Type destinationType,
        ParameterExpression ctxParam,
        MapperRegistry registry)
    {
        var sourceElement = ExecutionPlanBuilder.GetEnumerableElementType(source.Type);
        var plan = Plan(destinationType);
        if (sourceElement is null || plan is null)
            throw new AtlasMappingException(UnsupportedMessage(source.Type, destinationType));

        var enumerableType = typeof(IEnumerable<>).MakeGenericType(sourceElement);
        var enumerable = source.Type.IsAssignableTo(enumerableType) ? source : Expression.Convert(source, enumerableType);
        var mapped = Expression.Call(
            ElementMapper(plan.Value.Kind, sourceElement, plan.Value.Element),
            Expression.Constant(registry),
            enumerable,
            ctxParam);

        return Finish(mapped, destinationType, plan.Value);
    }

    private static MethodInfo ElementMapper(DestinationKind kind, Type sourceElement, Type destinationElement)
    {
        var name = kind == DestinationKind.Array ? nameof(MappingInvoker.InvokeToArray) : nameof(MappingInvoker.InvokeToList);
        return typeof(MappingInvoker)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .MakeGenericMethod(sourceElement, destinationElement);
    }

    private static Expression Finish(Expression mapped, Type destinationType, DestinationPlan plan)
    {
        var built = plan.Kind switch
        {
            DestinationKind.Set => Expression.New(
                typeof(HashSet<>).MakeGenericType(plan.Element).GetConstructor([EnumerableOf(plan.Element)])!,
                mapped),
            DestinationKind.Constructed => Expression.New(plan.Constructor!, mapped),
            _ => mapped,
        };
        return built.Type == destinationType ? built : Expression.Convert(built, destinationType);
    }

    private static DestinationPlan? Plan(Type destination)
    {
        var element = ExecutionPlanBuilder.GetEnumerableElementType(destination);
        if (element is null) return null;
        if (destination.IsArray)
            return destination.IsSZArray ? new DestinationPlan(DestinationKind.Array, element, null) : null;
        if (destination.IsAssignableFrom(typeof(List<>).MakeGenericType(element)))
            return new DestinationPlan(DestinationKind.List, element, null);
        if (IsSetInterface(destination, element))
            return new DestinationPlan(DestinationKind.Set, element, null);

        var constructor = destination.IsAbstract ? null : EnumerableConstructor(destination, element);
        return constructor is null ? null : new DestinationPlan(DestinationKind.Constructed, element, constructor);
    }

    private static ConstructorInfo? EnumerableConstructor(Type destination, Type element)
    {
        var enumerable = EnumerableOf(element);
        return destination.GetConstructors().FirstOrDefault(constructor =>
            constructor.GetParameters() is [{ } parameter] && parameter.ParameterType == enumerable);
    }

    private static bool IsSetInterface(Type destination, Type element) =>
        destination == typeof(ISet<>).MakeGenericType(element)
        || destination == typeof(IReadOnlySet<>).MakeGenericType(element);

    private static Type EnumerableOf(Type element) => typeof(IEnumerable<>).MakeGenericType(element);
}
