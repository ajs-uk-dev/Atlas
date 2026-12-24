using System.Reflection;

namespace Atlas.Internal;

/// <summary>
/// Resolves inheritance relationships between TypeMaps at config-build time. See
/// design §6 (algorithm) and §7 (codegen interaction).
/// </summary>
internal static class InheritanceMerger
{
    /// <summary>
    /// Copies explicit base config (ForMember / ForCtorParam / Ignore) onto the derived TypeMap
    /// per AutoMapper §6.3 precedence: derived explicit beats base explicit beats derived
    /// convention. Convention-resolved base bindings (IsExplicit=false) do NOT propagate —
    /// the derived map re-resolves its own conventions.
    /// </summary>
    public static void MergeBaseConfig(TypeMap baseTm, TypeMap derivedTm) =>
        MergeBaseConfig(baseTm, derivedTm, mergeHooks: true, new HashSet<PropertyMap>());

    private static void MergeBaseConfig(TypeMap baseTm, TypeMap derivedTm, bool mergeHooks, HashSet<PropertyMap> inherited)
    {
        var explicitBindings = baseTm.PropertyMaps
            .Where(pm => pm.IsExplicit)
            .OrderBy(pm => pm.DestinationCtorParameter is not null);
        foreach (var basePm in explicitBindings)
            MergeBinding(basePm, derivedTm, inherited);

        // TypeMap-level flag merge (OR semantics: once set, stays set).
        if (baseTm.PreserveReferences)
            derivedTm.PreserveReferences = true;

        if (mergeHooks)
            MergeHooks(baseTm, derivedTm);
    }

    private static void MergeBinding(PropertyMap basePm, TypeMap derivedTm, HashSet<PropertyMap> inherited)
    {
        if (basePm.DestinationPath is { Count: > 1 } path && DerivedOverridesPath(derivedTm, path, inherited))
            return;

        var derivedPm = FindDerivedBinding(basePm, derivedTm);
        if (derivedPm is null)
        {
            var clone = CreateDerivedBinding(basePm, derivedTm.DestinationType);
            if (clone is null) return;

            CopyConfig(basePm, clone);
            clone.IsExplicit = true;
            derivedTm.PropertyMaps.Add(clone);
            inherited.Add(clone);
            return;
        }

        if (derivedPm.IsExplicit) return;
        CopyConfig(basePm, derivedPm);
        derivedPm.IsExplicit = true;
        inherited.Add(derivedPm);
    }

    private static bool DerivedOverridesPath(
        TypeMap derivedTm, IReadOnlyList<PropertyInfo> basePath, IReadOnlySet<PropertyMap> inherited)
    {
        foreach (var pm in derivedTm.PropertyMaps)
        {
            if (!pm.IsExplicit || pm.DestinationCtorParameter is not null || inherited.Contains(pm)) continue;
            var names = pm.DestinationPath is { } path ? path.Select(p => p.Name).ToArray() : [pm.Name];
            var shared = Math.Min(names.Length, basePath.Count);
            if (names.Take(shared).SequenceEqual(basePath.Take(shared).Select(p => p.Name)))
                return true;
        }
        return false;
    }

    private static PropertyMap? FindDerivedBinding(PropertyMap basePm, TypeMap derivedTm)
    {
        if (basePm.DestinationCtorParameter is null)
            return derivedTm.PropertyMaps.FirstOrDefault(p => p.Name == basePm.Name);

        if (FindPlanConstructorParameter(derivedTm.DestinationType, basePm.Name) is not null)
            return derivedTm.PropertyMaps.FirstOrDefault(p =>
                p.DestinationCtorParameter is not null
                && string.Equals(p.Name, basePm.Name, StringComparison.OrdinalIgnoreCase));

        var property = FindWritableProperty(derivedTm.DestinationType, basePm.Name);
        return property is null ? null : derivedTm.PropertyMaps.FirstOrDefault(p => p.Name == property.Name);
    }

    private static PropertyMap? CreateDerivedBinding(PropertyMap basePm, Type derivedDestination)
    {
        if (basePm.DestinationCtorParameter is not null)
            return CreateConstructorBinding(basePm.Name, derivedDestination);
        if (basePm.DestinationPath is { Count: > 1 } basePath)
            return CreatePathBinding(basePath, derivedDestination);

        var derivedProp = derivedDestination.GetProperty(basePm.Name);
        return derivedProp is null ? null : PropertyMap.ForProperty(derivedProp);
    }

    private static PropertyMap? CreateConstructorBinding(string parameterName, Type derivedDestination)
    {
        var parameter = FindPlanConstructorParameter(derivedDestination, parameterName);
        if (parameter is not null)
            return PropertyMap.ForCtorParam(parameter);

        var property = FindWritableProperty(derivedDestination, parameterName);
        return property is null ? null : PropertyMap.ForProperty(property);
    }

    private static ParameterInfo? FindPlanConstructorParameter(Type destination, string parameterName) =>
        ConfigurationValidator.SelectConstructorUsedByPlan(destination)?.GetParameters()
            .FirstOrDefault(p => string.Equals(p.Name, parameterName, StringComparison.OrdinalIgnoreCase));

    private static PropertyInfo? FindWritableProperty(Type destination, string name)
    {
        var property = destination.GetProperty(name)
            ?? destination.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        return property?.SetMethod is { IsPublic: true } ? property : null;
    }

    private static PropertyMap? CreatePathBinding(IReadOnlyList<PropertyInfo> basePath, Type derivedDestination)
    {
        var path = new List<PropertyInfo>(basePath.Count);
        var current = derivedDestination;
        foreach (var step in basePath)
        {
            var property = current.GetProperty(step.Name);
            if (property is null) return null;
            path.Add(property);
            current = property.PropertyType;
        }
        return PropertyMap.ForPath(path);
    }

    private static void MergeHooks(TypeMap baseTm, TypeMap derivedTm)
    {
        // BeforeHooks: prepend base's hooks so they run FIRST at runtime (base-first).
        if (baseTm.BeforeHooks.Count > 0)
            derivedTm.BeforeHooks.InsertRange(0, baseTm.BeforeHooks);

        // AfterHooks: append base's hooks so they run LAST at runtime (stack-unwind order:
        // derived's AfterHooks fire first, then base's).
        if (baseTm.AfterHooks.Count > 0)
            derivedTm.AfterHooks.AddRange(baseTm.AfterHooks);
    }

    private static void CopyConfig(PropertyMap source, PropertyMap target)
    {
        target.SourcePath = source.SourcePath;
        target.HasConstant = source.HasConstant;
        target.ConstantValue = source.ConstantValue;
        target.CustomExpression = source.CustomExpression;
        target.Ignored = source.Ignored;
        target.PreCondition = source.PreCondition;
        target.Condition = source.Condition;
        target.NullSubstitute = source.NullSubstitute;
        // Note: do NOT copy DestinationProperty / DestinationCtorParameter — those are
        // already correctly bound to the target's PropertyMap.
        // For Ignore-only bindings: source.SourcePath is null, which is fine — target gets null too.
    }

    /// <summary>
    /// Three-phase pass over the registered TypeMaps:
    /// 1. Propagate <see cref="TypeMap.IncludedBases"/> entries onto the corresponding base
    ///    TypeMap's <see cref="TypeMap.IncludedDerived"/>.
    /// 2. In topological order (base-before-derived), merge each base's explicit config into
    ///    each derived TypeMap.
    /// 3. Sort each <see cref="TypeMap.IncludedDerived"/> list most-derived-first for runtime
    ///    dispatch ordering.
    /// </summary>
    public static void Resolve(IReadOnlyList<TypeMap> typeMaps, IReadOnlyDictionary<TypePair, TypeMap> pairIndex)
    {
        // Phase 1: propagate IncludeBase declarations.
        foreach (var tm in typeMaps)
        {
            foreach (var basePair in tm.IncludedBases)
            {
                if (!pairIndex.TryGetValue(basePair, out var baseTm)) continue; // validator reports
                if (baseTm.IncludedDerived.Contains(tm.Pair)) continue;          // idempotent
                baseTm.IncludedDerived.Add(tm.Pair);
            }
        }

        // Phase 2: merge in topological order. Cycles impossible by C# type system.
        var sorted = TopologicalSort(typeMaps, pairIndex);
        var inherited = new HashSet<PropertyMap>();
        foreach (var tm in sorted)
        {
            foreach (var derivedPair in tm.IncludedDerived)
            {
                if (!pairIndex.TryGetValue(derivedPair, out var derivedTm)) continue;
                MergeBaseConfig(tm, derivedTm, mergeHooks: false, inherited);
            }
        }
        InheritHooks(sorted, pairIndex);

        // Phase 3: sort each IncludedDerived list most-derived-first.
        foreach (var tm in typeMaps)
        {
            SortMostDerivedFirst(tm.IncludedDerived);
        }
    }

    /// <summary>
    /// Gives every derived map the hooks of all its ancestors, each hook object once however many
    /// include paths lead to the map: base-first for BeforeHooks, nearest-first for AfterHooks.
    /// </summary>
    private static void InheritHooks(
        IReadOnlyList<TypeMap> sortedMaps,
        IReadOnlyDictionary<TypePair, TypeMap> pairIndex)
    {
        var basesByDerived = new Dictionary<TypeMap, List<TypeMap>>();
        foreach (var baseTm in sortedMaps)
        {
            foreach (var derivedPair in baseTm.IncludedDerived)
            {
                if (!pairIndex.TryGetValue(derivedPair, out var derivedTm)) continue;
                if (!basesByDerived.TryGetValue(derivedTm, out var bases))
                    basesByDerived[derivedTm] = bases = new List<TypeMap>();
                bases.Add(baseTm);
            }
        }

        foreach (var derivedTm in sortedMaps)
        {
            if (!basesByDerived.TryGetValue(derivedTm, out var bases)) continue;
            derivedTm.BeforeHooks.InsertRange(0, DistinctHooks(bases.SelectMany(b => b.BeforeHooks)));
            derivedTm.AfterHooks.AddRange(DistinctHooks(Enumerable.Reverse(bases).SelectMany(b => b.AfterHooks)));
        }
    }

    private static List<HookEntry> DistinctHooks(IEnumerable<HookEntry> hooks) =>
        hooks.Distinct<HookEntry>(ReferenceEqualityComparer.Instance).ToList();

    /// <summary>
    /// Returns typeMaps in an order where every base TypeMap appears before its derived TypeMaps.
    /// Edges are built from <see cref="TypeMap.IncludedDerived"/> (populated during Phase 1 for
    /// both Include and IncludeBase declarations). Standard Kahn's algorithm; cycles are impossible
    /// because IncludedDerived edges follow C# inheritance.
    /// </summary>
    private static List<TypeMap> TopologicalSort(
        IReadOnlyList<TypeMap> typeMaps,
        IReadOnlyDictionary<TypePair, TypeMap> pairIndex)
    {
        // Build adjacency using IncludedDerived as the edge source.
        // After Phase 1, IncludedDerived contains every base->derived relationship the user
        // declared (via Include or IncludeBase). Topo order then merges base before derived.
        var children = new Dictionary<TypeMap, List<TypeMap>>();
        var inDegree = new Dictionary<TypeMap, int>();
        foreach (var tm in typeMaps) { children[tm] = new(); inDegree[tm] = 0; }

        foreach (var tm in typeMaps)
        {
            foreach (var derivedPair in tm.IncludedDerived)
            {
                if (!pairIndex.TryGetValue(derivedPair, out var derivedTm)) continue;
                children[tm].Add(derivedTm);
                inDegree[derivedTm]++;
            }
        }

        var queue = new Queue<TypeMap>(typeMaps.Where(tm => inDegree[tm] == 0));
        var result = new List<TypeMap>(typeMaps.Count);
        var seen = new HashSet<TypeMap>();
        while (queue.Count > 0)
        {
            var tm = queue.Dequeue();
            if (!seen.Add(tm)) continue;
            result.Add(tm);
            foreach (var child in children[tm])
            {
                inDegree[child]--;
                if (inDegree[child] == 0) queue.Enqueue(child);
            }
        }

        // Cycles are impossible by C# inheritance — but if anything got missed (e.g. dangling
        // IncludeBase referencing unregistered map), append to keep total count.
        foreach (var tm in typeMaps)
            if (!seen.Contains(tm)) result.Add(tm);
        return result;
    }

    private static void SortMostDerivedFirst(List<TypePair> includedDerived)
    {
        if (includedDerived.Count < 2) return;
        var remaining = new List<TypePair>(includedDerived);
        includedDerived.Clear();
        while (remaining.Count > 0)
        {
            var next = remaining.FindIndex(pair => !remaining.Any(other => IsMoreDerived(other, pair)));
            if (next < 0) next = 0;
            includedDerived.Add(remaining[next]);
            remaining.RemoveAt(next);
        }
    }

    private static bool IsMoreDerived(TypePair candidate, TypePair other) =>
        candidate.Source != other.Source && other.Source.IsAssignableFrom(candidate.Source);
}
