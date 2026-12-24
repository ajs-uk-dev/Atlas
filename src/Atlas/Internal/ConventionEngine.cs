using System.Reflection;

namespace Atlas.Internal;

/// <summary>
/// Resolves destination members to source-side member paths using naming conventions and
/// optional flattening. Pure: no DI, no state. Algorithm per design §6.
/// </summary>
internal static class ConventionEngine
{
    public static SourceMemberPath? TryResolve(
        Type sourceType,
        PropertyInfo destinationMember,
        ConventionOptions options,
        Func<Type, Type, bool>? hasRegisteredMap = null,
        SourcePropertyCache? cache = null) =>
        TryResolveByName(sourceType, destinationMember.Name, destinationMember.PropertyType, options, hasRegisteredMap, cache);

    public static SourceMemberPath? TryResolveByName(
        Type sourceType,
        string destinationName,
        Type destinationType,
        ConventionOptions options,
        Func<Type, Type, bool>? hasRegisteredMap = null,
        SourcePropertyCache? cache = null)
    {
        cache ??= new SourcePropertyCache();
        var destLogical = NamingConventionTranslator.ToCanonical(destinationName, options.DestinationConvention);
        var comparer = options.CaseSensitive ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

        var direct = MatchDirect(cache.GetReadable(sourceType, options.SourceConvention), destLogical, comparer);
        if (direct is not null && IsCompatible(direct.PropertyType, destinationType, hasRegisteredMap))
            return new SourceMemberPath([direct]);

        var segments = NamingConventionTranslator.SplitPascal(destLogical);
        if (segments.Count > 1)
        {
            var walk = new PathWalk(options.SourceConvention, comparer, cache);
            var path = TryWalkPath(sourceType, segments, 0, walk);
            if (path is not null && IsCompatible(path[^1].PropertyType, destinationType, hasRegisteredMap))
                return new SourceMemberPath(path);
        }

        return null;
    }

    /// <summary>
    /// Populates <paramref name="typeMap"/>'s <see cref="TypeMap.PropertyMaps"/> with one entry per
    /// destination binding (constructor parameter or writable property) that isn't already configured.
    /// Convention-resolved source paths are attached when found; unmatched bindings remain unresolved
    /// so validation can report them.
    /// </summary>
    public static void ResolveMissingMembers(
        TypeMap typeMap,
        ConventionOptions options,
        Func<Type, Type, bool>? hasRegisteredMap = null,
        SourcePropertyCache? cache = null)
    {
        options = ApplyProfile(options, typeMap.OriginatingProfile);
        cache ??= new SourcePropertyCache();
        var existingNames = new HashSet<string>(
            typeMap.PropertyMaps.Select(p => p.Name),
            StringComparer.OrdinalIgnoreCase);

        // Also add top intermediates of multi-level DestinationPath bindings to existingNames,
        // so convention-based resolution skips them. A ForPath(d => d.Child!.Name) covers
        // "Child" at the top level and should prevent a separate convention-resolution pm
        // from being auto-created for it.
        var coveredTopIntermediates = new HashSet<string>(
            typeMap.PropertyMaps
                .Where(p => p.DestinationPath is { Count: > 1 })
                .Select(p => p.DestinationPath![0].Name),
            StringComparer.OrdinalIgnoreCase);
        foreach (var name in coveredTopIntermediates)
            existingNames.Add(name);

        var parameterless = typeMap.DestinationType.GetConstructor(Type.EmptyTypes);
        var hasParameterless = parameterless is { IsPublic: true };

        if (!hasParameterless)
        {
            var ctor = typeMap.DestinationType
                .GetConstructors(BindingFlags.Public | BindingFlags.Instance)
                .OrderByDescending(c => c.GetParameters().Length)
                .FirstOrDefault();
            if (ctor is not null)
            {
                // Per design §7.3: constructor parameter names match case-insensitively, regardless
                // of the configured CaseSensitive flag (parameter names are conventionally camelCase
                // while source members are typically PascalCase).
                var ctorOptions = options with { CaseSensitive = false };
                foreach (var param in ctor.GetParameters())
                {
                    if (param.Name is null) continue;
                    if (existingNames.Contains(param.Name)) continue;
                    var pm = PropertyMap.ForCtorParam(param);
                    pm.SourcePath = TryResolveByName(typeMap.SourceType, param.Name, param.ParameterType, ctorOptions, hasRegisteredMap, cache);
                    typeMap.PropertyMaps.Add(pm);
                    existingNames.Add(param.Name);
                }
            }
        }

        foreach (var prop in GetWritableProperties(typeMap.DestinationType))
        {
            if (existingNames.Contains(prop.Name)) continue;
            var pm = PropertyMap.ForProperty(prop);
            pm.SourcePath = TryResolve(typeMap.SourceType, prop, options, hasRegisteredMap, cache);
            typeMap.PropertyMaps.Add(pm);
        }
    }

    private static IEnumerable<PropertyInfo> GetWritableProperties(Type t) =>
        t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.SetMethod is { IsPublic: true } && p.GetIndexParameters().Length == 0);

    /// <summary>
    /// Overlays the profile's own convention settings on the configuration-level
    /// <paramref name="options"/>; a setting the profile leaves unset keeps the configuration value.
    /// </summary>
    internal static ConventionOptions ApplyProfile(ConventionOptions options, MapperProfile? profile) =>
        profile is null
            ? options
            : new ConventionOptions(
                profile.SourceMemberNamingConvention ?? options.SourceConvention,
                profile.DestinationMemberNamingConvention ?? options.DestinationConvention,
                profile.CaseSensitive ?? options.CaseSensitive);

    private static PropertyInfo? MatchDirect(
        IReadOnlyList<CanonicalProperty> sourceProperties,
        string destLogical,
        StringComparer comparer)
    {
        foreach (var candidate in sourceProperties)
        {
            if (comparer.Equals(candidate.CanonicalName, destLogical))
                return candidate.Property;
        }
        return null;
    }

    private readonly record struct PathWalk(
        NamingConvention SourceConvention,
        StringComparer Comparer,
        SourcePropertyCache Cache);

    private static List<PropertyInfo>? TryWalkPath(
        Type currentType,
        IReadOnlyList<string> segments,
        int startIndex,
        PathWalk walk)
    {
        if (startIndex >= segments.Count) return [];
        var properties = walk.Cache.GetReadable(currentType, walk.SourceConvention);
        var name = string.Empty;
        for (var end = startIndex; end < segments.Count; end++)
        {
            name += segments[end];
            var path = TryWalkStep(properties, name, segments, end + 1, walk);
            if (path is not null) return path;
        }
        return null;
    }

    private static List<PropertyInfo>? TryWalkStep(
        IReadOnlyList<CanonicalProperty> properties,
        string name,
        IReadOnlyList<string> segments,
        int nextIndex,
        PathWalk walk)
    {
        foreach (var candidate in properties)
        {
            if (!walk.Comparer.Equals(candidate.CanonicalName, name)) continue;

            if (nextIndex == segments.Count)
                return [candidate.Property];

            var rest = TryWalkPath(candidate.Property.PropertyType, segments, nextIndex, walk);
            if (rest is null) continue;
            rest.Insert(0, candidate.Property);
            return rest;
        }
        return null;
    }

    /// <summary>
    /// Loose compatibility check: does it make sense to attempt a mapping from src to dst type?
    /// Validation (§8) runs the strict version against the registry; this only filters obvious nonsense.
    /// </summary>
    private static bool IsCompatible(Type src, Type dst, Func<Type, Type, bool>? hasRegisteredMap)
    {
        if (dst.IsAssignableFrom(src)) return true;
        if (NumericConversions.HasImplicitConversion(src, dst)) return true;
        if (EnumConversions.HasImplicitConversion(src, dst)) return true;   // NEW
        if (NullableConversions.IsUnwrapConvertible(src, dst)) return true;
        if (IsEnumerable(src) && IsEnumerable(dst)) return true;
        if (IsComplex(src) && IsComplex(dst)) return true;
        if (hasRegisteredMap is not null && hasRegisteredMap(src, dst)) return true;
        return false;
    }

    private static bool IsEnumerable(Type t) =>
        t != typeof(string) && typeof(System.Collections.IEnumerable).IsAssignableFrom(t);

    private static bool IsComplex(Type t)
    {
        if (t.IsPrimitive) return false;
        if (t == typeof(string)) return false;
        if (t == typeof(decimal)) return false;
        if (t == typeof(DateTime) || t == typeof(DateTimeOffset)) return false;
        if (t == typeof(Guid)) return false;
        if (t.IsEnum) return false;
        if (Nullable.GetUnderlyingType(t) is not null) return false;
        return t.IsClass || (t.IsValueType && !t.IsPrimitive);
    }
}
