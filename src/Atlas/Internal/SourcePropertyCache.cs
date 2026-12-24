using System.Reflection;

namespace Atlas.Internal;

/// <summary>
/// One readable public instance property with its name translated to the canonical form.
/// </summary>
internal readonly record struct CanonicalProperty(PropertyInfo Property, string CanonicalName);

/// <summary>
/// Per-build cache of the readable properties of source types, so the convention engine reflects
/// over each type once instead of once per destination member. Not thread-safe: scoped to one
/// configuration build.
/// </summary>
internal sealed class SourcePropertyCache
{
    private readonly Dictionary<(Type Type, NamingConvention Convention), IReadOnlyList<CanonicalProperty>> _byType = new();

    public IReadOnlyList<CanonicalProperty> GetReadable(Type type, NamingConvention convention)
    {
        var key = (type, convention);
        if (_byType.TryGetValue(key, out var cached)) return cached;

        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetMethod is { IsPublic: true } && p.GetIndexParameters().Length == 0)
            .Select(p => new CanonicalProperty(p, NamingConventionTranslator.ToCanonical(p.Name, convention)))
            .ToArray();
        _byType[key] = properties;
        return properties;
    }
}
