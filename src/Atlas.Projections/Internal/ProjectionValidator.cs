using Atlas.Internal;

namespace Atlas.Projections.Internal;

/// <summary>
/// Walks a <see cref="MapperRegistry"/> from a root <see cref="TypePair"/> and reports every
/// reachable binding that the projection builder will not be able to translate. Algorithm per
/// design §5.2.
/// </summary>
internal static class ProjectionValidator
{
    public static void Validate(MapperRegistry registry, TypePair root, int maxDepth)
    {
        var diagnostics = new List<ProjectionDiagnostic>();
        var visited = new HashSet<TypePair>();
        Walk(root, depth: 0, registry, visited, diagnostics, maxDepth);
        if (diagnostics.Count > 0)
            throw new AtlasProjectionException(diagnostics);
    }

    private static void Walk(
        TypePair pair,
        int depth,
        MapperRegistry registry,
        HashSet<TypePair> visited,
        List<ProjectionDiagnostic> diagnostics,
        int maxDepth)
    {
        var tm = registry.GetTypeMap(pair);
        var isEnumMap = tm is not null && EnumMapProjection.IsEnumMap(tm);
        if (depth >= maxDepth && !isEnumMap) return;
        if (!visited.Add(pair)) return;

        if (tm is null)
        {
            diagnostics.Add(new ProjectionDiagnostic(
                pair.Source, pair.Destination, "(no map registered)",
                $"No map registered for {pair.Source.Name} -> {pair.Destination.Name}."));
            return;
        }

        if (!ProjectionCompatibility.IsTypeMapProjectable(tm, out var typeMapReason))
        {
            diagnostics.Add(new ProjectionDiagnostic(
                pair.Source, pair.Destination, "(whole map)", typeMapReason!));
            return;
        }

        if (EnumMapProjection.IsEnumMap(tm))
        {
            if (!EnumMapProjection.TryGetUnresolvedReason(tm, out var enumReason))
                diagnostics.Add(new ProjectionDiagnostic(
                    pair.Source, pair.Destination, EnumMapProjection.DiagnosticMember, enumReason!));
            return;
        }

        foreach (var pm in tm.PropertyMaps)
            WalkBinding(pm, pair, depth, registry, visited, diagnostics, maxDepth);
    }

    private static void WalkBinding(
        PropertyMap pm,
        TypePair pair,
        int depth,
        MapperRegistry registry,
        HashSet<TypePair> visited,
        List<ProjectionDiagnostic> diagnostics,
        int maxDepth)
    {
        if (pm.Ignored) return;
        if (!ProjectionCompatibility.IsBindingProjectable(pm, out var bindingReason))
        {
            diagnostics.Add(new ProjectionDiagnostic(
                pair.Source, pair.Destination, pm.Name, bindingReason!));
            return;
        }
        if (pm.HasConstant) return;
        var leaf = pm.CustomExpression?.Body.Type ?? pm.SourcePath?.Members[^1].PropertyType;
        if (leaf is null)
        {
            diagnostics.Add(new ProjectionDiagnostic(
                pair.Source, pair.Destination, pm.Name,
                "Unmapped — projection requires every destination binding resolved."));
            return;
        }

        ValidateConversion(pm.Name, leaf, pm.DestinationType, depth, registry, visited, diagnostics, maxDepth);
    }

    private static void ValidateConversion(
        string member,
        Type from,
        Type to,
        int depth,
        MapperRegistry registry,
        HashSet<TypePair> visited,
        List<ProjectionDiagnostic> diagnostics,
        int maxDepth)
    {
        var pair = new TypePair(from, to);
        var hasMap = registry.GetTypeMap(pair) is not null;
        var inlinesSelfMap = from == to && from.IsClass && from != typeof(string) && hasMap;
        if (!inlinesSelfMap && ScalarConversion.IsSupported(from, to)) return;
        if (!inlinesSelfMap && EnumMapProjection.IsNullableShape(registry, from, to))
        {
            if (!EnumMapProjection.TryGetUnresolvedReasonForShape(from, to, out var shapeReason))
                diagnostics.Add(new ProjectionDiagnostic(from, to, EnumMapProjection.DiagnosticMember, shapeReason!));
            return;
        }

        // Dictionary<,> destinations are out-of-scope for v1; the validator does not special-case them.
        if (!inlinesSelfMap && IsCollection(from) && IsCollection(to))
        {
            if (!ProjectedCollection.CanBuild(from, to))
            {
                diagnostics.Add(new ProjectionDiagnostic(from, to, member, CollectionDestinations.UnsupportedMessage(from, to)));
                return;
            }
            ValidateConversion(
                member, GetEnumerableElementType(from)!, GetEnumerableElementType(to)!,
                depth + 1, registry, visited, diagnostics, maxDepth);
            return;
        }

        Walk(pair, depth + 1, registry, visited, diagnostics, maxDepth);
    }

    private static bool IsCollection(Type t) =>
        t != typeof(string) && typeof(System.Collections.IEnumerable).IsAssignableFrom(t);

    private static Type? GetEnumerableElementType(Type t)
    {
        if (t.IsArray) return t.GetElementType();
        foreach (var i in new[] { t }.Concat(t.GetInterfaces()))
            if (i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                return i.GetGenericArguments()[0];
        return null;
    }
}
