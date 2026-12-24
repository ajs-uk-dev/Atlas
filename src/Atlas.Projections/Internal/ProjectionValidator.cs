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
        var context = new Context(registry, [], [], maxDepth);
        Walk(root, depth: 0, context);
        if (context.Diagnostics.Count > 0)
            throw new AtlasProjectionException(context.Diagnostics.Distinct().ToList());
    }

    private static void Walk(TypePair pair, int depth, Context context)
    {
        var tm = context.Registry.GetTypeMap(pair);
        var isEnumMap = tm is not null && EnumMapProjection.IsEnumMap(tm);
        if (depth >= context.MaxDepth && !isEnumMap) return;
        if (context.WalkedDepths.TryGetValue(pair, out var walkedAt) && walkedAt <= depth) return;
        context.WalkedDepths[pair] = depth;

        if (tm is null)
        {
            context.Diagnostics.Add(MissingMapDiagnostic.For(pair));
            return;
        }

        ValidateTypeMap(tm, pair, depth, context);
    }

    private static void ValidateTypeMap(TypeMap tm, TypePair pair, int depth, Context context)
    {
        if (!ProjectionCompatibility.IsTypeMapProjectable(tm, out var typeMapReason))
        {
            context.Diagnostics.Add(new ProjectionDiagnostic(
                pair.Source, pair.Destination, "(whole map)", typeMapReason!));
            return;
        }

        if (EnumMapProjection.IsEnumMap(tm))
        {
            if (!EnumMapProjection.TryGetUnresolvedReason(tm, out var enumReason))
                context.Diagnostics.Add(new ProjectionDiagnostic(
                    pair.Source, pair.Destination, EnumMapProjection.DiagnosticMember, enumReason!));
            return;
        }

        foreach (var pm in tm.PropertyMaps)
            WalkBinding(pm, pair, depth, context);
    }

    private static void WalkBinding(PropertyMap pm, TypePair pair, int depth, Context context)
    {
        if (pm.Ignored) return;
        if (!ProjectionCompatibility.IsBindingProjectable(pm, out var bindingReason))
        {
            context.Diagnostics.Add(new ProjectionDiagnostic(
                pair.Source, pair.Destination, pm.Name, bindingReason!));
            return;
        }
        if (pm.HasConstant) return;
        var leaf = pm.CustomExpression?.Body.Type ?? pm.SourcePath?.Members[^1].PropertyType;
        if (leaf is null)
        {
            context.Diagnostics.Add(new ProjectionDiagnostic(
                pair.Source, pair.Destination, pm.Name,
                "Unmapped — projection requires every destination binding resolved."));
            return;
        }

        ValidateConversion(pm.Name, new TypePair(leaf, pm.DestinationType), depth, [], context);
    }

    private static void ValidateConversion(
        string member, TypePair pair, int depth, HashSet<TypePair> unwrapped, Context context)
    {
        var (from, to) = (pair.Source, pair.Destination);
        var hasMap = context.Registry.GetTypeMap(pair) is not null;
        var inlinesSelfMap = from == to && from.IsClass && from != typeof(string) && hasMap;
        if (!inlinesSelfMap && ScalarConversion.IsSupported(from, to)) return;
        if (!inlinesSelfMap && EnumMapProjection.IsNullableShape(context.Registry, from, to))
        {
            if (!EnumMapProjection.TryGetUnresolvedReasonForShape(from, to, out var shapeReason))
                context.Diagnostics.Add(new ProjectionDiagnostic(
                    from, to, EnumMapProjection.DiagnosticMember, shapeReason!));
            return;
        }

        // Dictionary<,> destinations are out-of-scope for v1; the validator does not special-case them.
        if (!inlinesSelfMap && IsCollection(from) && IsCollection(to))
        {
            ValidateCollection(member, pair, depth, unwrapped, context);
            return;
        }

        Walk(pair, depth + 1, context);
    }

    private static void ValidateCollection(
        string member, TypePair pair, int depth, HashSet<TypePair> unwrapped, Context context)
    {
        var (from, to) = (pair.Source, pair.Destination);
        if (!ProjectedCollection.CanBuild(from, to))
        {
            context.Diagnostics.Add(new ProjectionDiagnostic(
                from, to, member, CollectionDestinations.UnsupportedMessage(from, to)));
            return;
        }

        var element = new TypePair(GetEnumerableElementType(from)!, GetEnumerableElementType(to)!);
        if (!unwrapped.Add(pair))
        {
            ValidateRepeatedCollection(pair, depth, context);
            return;
        }

        var elementDepth = IsUnmappedCollection(element, context.Registry) ? depth + 1 : depth;
        ValidateConversion(member, element, elementDepth, unwrapped, context);
    }

    private static void ValidateRepeatedCollection(TypePair pair, int depth, Context context)
    {
        if (context.Registry.GetTypeMap(pair) is null)
            context.Diagnostics.Add(MissingMapDiagnostic.For(pair));
        else
            Walk(pair, depth + 1, context);
    }

    private static bool IsUnmappedCollection(TypePair pair, MapperRegistry registry) =>
        IsCollectionPair(pair) && registry.GetTypeMap(pair) is null;

    private static bool IsCollectionPair(TypePair pair) =>
        IsCollection(pair.Source) && IsCollection(pair.Destination);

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

    private sealed record Context(
        MapperRegistry Registry,
        Dictionary<TypePair, int> WalkedDepths,
        List<ProjectionDiagnostic> Diagnostics,
        int MaxDepth);
}
