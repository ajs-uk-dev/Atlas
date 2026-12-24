using System.Linq.Expressions;
using System.Reflection;
using Atlas.Internal;

namespace Atlas.Projections.Internal;

/// <summary>
/// Builds the destination collection from a projected element sequence, for exactly the
/// destination shapes the in-memory mapper supports (<see cref="CollectionDestinations.CanBuild"/>):
/// one-dimensional arrays, types a <c>List&lt;T&gt;</c> is assignable to, <c>ISet&lt;T&gt;</c> and
/// <c>IReadOnlySet&lt;T&gt;</c> as <c>HashSet&lt;T&gt;</c>, and concrete types with a public
/// constructor taking exactly <c>IEnumerable&lt;T&gt;</c>. An <c>IEnumerable&lt;T&gt;</c> destination
/// keeps the sequence unmaterialised.
/// </summary>
internal static class ProjectedCollection
{
    public const string DiagnosticMember = "(collection)";

    public static bool CanBuild(Type from, Type to) =>
        ExecutionPlanBuilder.GetEnumerableElementType(from) is not null && CollectionDestinations.CanBuild(to);

    /// <exception cref="AtlasProjectionException">The pair is not a collection shape the projection can build.</exception>
    public static void ThrowIfUnsupported(Type from, Type to)
    {
        if (CanBuild(from, to)) return;
        throw new AtlasProjectionException(new[]
        {
            new ProjectionDiagnostic(from, to, DiagnosticMember, CollectionDestinations.UnsupportedMessage(from, to))
        });
    }

    public static Expression Finish(Expression sequence, Type target, Type element)
    {
        var enumerableOfElement = typeof(IEnumerable<>).MakeGenericType(element);
        if (target == enumerableOfElement) return sequence;
        if (target.IsArray) return Enumerable(nameof(System.Linq.Enumerable.ToArray), element, sequence);

        var list = typeof(List<>).MakeGenericType(element);
        if (target.IsAssignableFrom(list))
            return ConvertIfNeeded(Enumerable(nameof(System.Linq.Enumerable.ToList), element, sequence), target);

        var constructor = IsSetInterface(target, element)
            ? typeof(HashSet<>).MakeGenericType(element).GetConstructor([enumerableOfElement])!
            : target.GetConstructor([enumerableOfElement])!;
        return ConvertIfNeeded(Expression.New(constructor, sequence), target);
    }

    private static Expression Enumerable(string method, Type element, Expression sequence) =>
        Expression.Call(typeof(System.Linq.Enumerable), method, [element], sequence);

    private static Expression ConvertIfNeeded(Expression built, Type target) =>
        built.Type == target ? built : Expression.Convert(built, target);

    private static bool IsSetInterface(Type target, Type element) =>
        target == typeof(ISet<>).MakeGenericType(element)
        || target == typeof(IReadOnlySet<>).MakeGenericType(element);
}
