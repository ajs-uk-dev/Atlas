using System.Collections.Concurrent;

namespace Atlas.Internal;

/// <summary>
/// Holds the type-map definitions and the cache of compiled mapping delegates.
/// Built once during configuration; read-only afterward except for lazy delegate caching
/// and on-demand materialization of open-generic closed pairs.
/// </summary>
internal sealed class MapperRegistry
{
    private readonly ConcurrentDictionary<TypePair, TypeMap> _typeMaps;
    private readonly ConcurrentDictionary<TypePair, PairEntry> _pairs = new();
    private readonly ConcurrentDictionary<TypePair, PairEntry> _updatePairs = new();
    private readonly ConcurrentDictionary<TypePair, object> _objectMappers = new();
    private readonly ConcurrentDictionary<TypePair, int> _compileCounts = new();
    private readonly ContextRequirementAnalyzer _contextAnalyzer;
    private readonly Lock _compileLock = new();

    private readonly IReadOnlyList<OpenGenericTypeMap> _openGenericMaps;
    private readonly ValueTransformerCollection _globalTransformers;
    private readonly ConventionOptions _conventionOptions;

    public StringToEnumCache StringToEnumCache { get; }

    /// <summary>Convention options used during map materialization and codegen.</summary>
    public ConventionOptions ConventionOptions => _conventionOptions;

    /// <summary>
    /// The application's root <see cref="IServiceProvider"/> when Atlas is registered through
    /// <c>Atlas.Extensions.DependencyInjection</c>; otherwise <c>null</c>. Used by
    /// <c>HookResolver</c> to instantiate <see cref="IMappingAction{TSource,TDestination}"/>
    /// implementations via <c>ActivatorUtilities.CreateInstance</c>.
    /// </summary>
    public IServiceProvider? ServiceProvider { get; }

    /// <summary>
    /// Cached <see cref="IMappingAction{TSource, TDestination}"/> instances keyed by action type.
    /// Populated by <c>HookResolver</c> at codegen time; one entry per distinct action type
    /// regardless of how many TypeMaps reference it.
    /// </summary>
    internal Dictionary<Type, object> ActionInstances { get; } = new();

    public MapperRegistry(
        IEnumerable<TypeMap> typeMaps,
        StringToEnumCache? stringToEnumCache = null,
        IServiceProvider? serviceProvider = null,
        IReadOnlyList<OpenGenericTypeMap>? openGenericMaps = null,
        ValueTransformerCollection? globalTransformers = null,
        ConventionOptions? conventionOptions = null)
    {
        _typeMaps = new ConcurrentDictionary<TypePair, TypeMap>(
            typeMaps.ToDictionary(t => t.Pair));
        _contextAnalyzer = new ContextRequirementAnalyzer(this);
        StringToEnumCache = stringToEnumCache ?? new StringToEnumCache();
        ServiceProvider = serviceProvider;
        _openGenericMaps = openGenericMaps ?? Array.Empty<OpenGenericTypeMap>();
        _globalTransformers = globalTransformers ?? new ValueTransformerCollection();
        _conventionOptions = conventionOptions ?? new ConventionOptions(
            NamingConvention.PascalCase, NamingConvention.PascalCase, CaseSensitive: true);
    }

    public TypeMap? GetTypeMap(TypePair pair)
    {
        // Hot path: exact closed-pair match. ConcurrentDictionary read is lock-free.
        if (_typeMaps.TryGetValue(pair, out var m)) return m;

        // Stage 2: open-generic template scan.
        if (_openGenericMaps.Count > 0)
        {
            var template = FindMatchingOpenGenericTemplate(pair);
            if (template is not null)
            {
                // Materialize the closed pair via GetOrAdd. Under contention, the factory may
                // run more than once but only one TypeMap is stored — materialization is
                // idempotent (deterministic given the same pair + template + convention options).
                return _typeMaps.GetOrAdd(pair, p => MaterializeClosed(template, p));
            }
        }

        // Stage 3: dynamic-shape detector (Atlas v2 #10 — see docs/Atlas-Design-DynamicMapping.md §2.1)
        if (DynamicShape.IsDynamicPair(pair))
            return _typeMaps.GetOrAdd(pair, _ =>
                DynamicShape.MaterializeTypeMap(pair, _globalTransformers, _conventionOptions));

        return null;
    }

    public IReadOnlyCollection<TypeMap> AllTypeMaps => (IReadOnlyCollection<TypeMap>)_typeMaps.Values;

    /// <summary>Whether mapping <paramref name="pair"/> needs a <see cref="MappingContext"/> (some reachable map preserves references).</summary>
    public bool NeedsContext(TypePair pair) => _contextAnalyzer.Requires(pair);

    public bool TryGetDelegate(TypePair pair, out Delegate? del)
    {
        var found = _pairs.TryGetValue(pair, out var entry);
        del = entry?.Mapping;
        return found;
    }

    public bool HasDelegate(TypePair pair) => _pairs.ContainsKey(pair);

    public int CompileCountFor(TypePair pair) => _compileCounts.TryGetValue(pair, out var c) ? c : 0;

    /// <summary>
    /// Returns the compiled delegate for <paramref name="pair"/>, building and caching it
    /// (via <paramref name="compile"/>) on first request. Reads take no lock; the build runs under the
    /// compile lock, so concurrent callers see a single compile per type-pair.
    /// </summary>
    public Delegate GetOrCompile(TypePair pair, Func<TypePair, Delegate> compile)
    {
        if (_pairs.TryGetValue(pair, out var cached)) return cached.Mapping;
        return GetOrBuild(_pairs, pair, () => new PairEntry(compile(pair), NeedsContext(pair), isIdentity: false))!.Mapping;
    }

    public void Register(TypePair pair, Delegate del)
    {
        if (_pairs.ContainsKey(pair)) return;
        GetOrBuild(_pairs, pair, () => new PairEntry(del, NeedsContext(pair), isIdentity: false));
    }

    /// <summary>The cached entry for the pair, compiling its map or collection plan on first use; throws when the pair cannot be mapped.</summary>
    /// <exception cref="InvalidOperationException">No map is registered and the pair is neither two collections nor one type.</exception>
    public PairEntry GetEntry<TSource, TDestination>() =>
        TryGetEntry<TSource, TDestination>()
        ?? throw new InvalidOperationException($"No map registered for {typeof(TSource).Name} -> {typeof(TDestination).Name}.");

    /// <summary>As <see cref="GetEntry{TSource, TDestination}"/>, but returns <c>null</c> when the pair cannot be mapped.</summary>
    public PairEntry? TryGetEntry<TSource, TDestination>()
    {
        var pair = new TypePair(typeof(TSource), typeof(TDestination));
        return _pairs.TryGetValue(pair, out var entry) ? entry : AddEntry<TSource, TDestination>(pair);
    }

    /// <summary>
    /// True when the pair has no map and is not a collection pair, so items pass through unchanged.
    /// Compiles nothing: the identity entry is a trivial delegate.
    /// </summary>
    public bool IsIdentityPair<TSource, TDestination>()
    {
        var pair = new TypePair(typeof(TSource), typeof(TDestination));
        if (_pairs.TryGetValue(pair, out var entry)) return entry.IsIdentity;
        if (typeof(TSource) != typeof(TDestination)) return false;
        if (GetTypeMap(pair) is not null || ExecutionPlanBuilder.IsCollection(typeof(TSource))) return false;
        return AddEntry<TSource, TDestination>(pair) is { IsIdentity: true };
    }

    private PairEntry? AddEntry<TSource, TDestination>(TypePair pair) =>
        GetOrBuild(_pairs, pair, () => BuildEntry<TSource, TDestination>(pair));

    private PairEntry? BuildEntry<TSource, TDestination>(TypePair pair)
    {
        var needsContext = NeedsContext(pair);
        if (GetTypeMap(pair) is { } typeMap)
            return new PairEntry(ExecutionPlanBuilder.Build(typeMap, this).Compile(), needsContext, isIdentity: false);
        return UnmappedPairPlans.TryCreate<TSource, TDestination>(this, needsContext);
    }

    private PairEntry? GetOrBuild(ConcurrentDictionary<TypePair, PairEntry> cache, TypePair pair, Func<PairEntry?> build)
    {
        lock (_compileLock)
        {
            if (cache.TryGetValue(pair, out var existing)) return existing;
            var fresh = build();
            if (fresh is null) return null;
            cache[pair] = fresh;
            if (ReferenceEquals(cache, _pairs) && !fresh.IsIdentity)
                _compileCounts[pair] = CompileCountFor(pair) + 1;
            return fresh;
        }
    }

    /// <summary>The mapper for a boxed source of the given runtime type, resolved once per (runtime type, destination).</summary>
    public IObjectMapper<TDestination> GetObjectMapper<TDestination>(Type runtimeSourceType)
    {
        var pair = new TypePair(runtimeSourceType, typeof(TDestination));
        var mapper = _objectMappers.TryGetValue(pair, out var cached) ? cached : AddObjectMapper<TDestination>(pair);
        return System.Runtime.CompilerServices.Unsafe.As<IObjectMapper<TDestination>>(mapper);
    }

    private object AddObjectMapper<TDestination>(TypePair pair) =>
        _objectMappers.GetOrAdd(pair, static (key, registry) => ObjectMappers.Create<TDestination>(registry, key.Source), this);

    private OpenGenericTypeMap? FindMatchingOpenGenericTemplate(TypePair pair)
    {
        // Linear scan — open-generic registrations are typically a handful per app,
        // not enough to warrant a hashed lookup.
        foreach (var template in _openGenericMaps)
        {
            if (template.Matches(pair)) return template;
        }
        return null;
    }

    private TypeMap MaterializeClosed(OpenGenericTypeMap template, TypePair closedPair)
    {
        var tm = new TypeMap(closedPair.Source, closedPair.Destination, template.MemberList)
        {
            OriginatingProfile = template.OriginatingProfile,
            RegistrationOrigin = $"{template.RegistrationOrigin} " +
                                 $"(closed at runtime as ({closedPair.Source.Name}, {closedPair.Destination.Name}))",
            PreserveReferences = template.PreserveReferences,
        };

        // HasRegisteredMap probe — the convention engine uses this to decide whether to
        // emit a nested-map invoke for non-primitive property types. Reads the live
        // ConcurrentDictionary so previously-materialized closed pairs are visible.
        bool HasRegisteredMap(Type s, Type d) => _typeMaps.ContainsKey(new TypePair(s, d));
        ConventionEngine.ResolveMissingMembers(tm, _conventionOptions, HasRegisteredMap);

        // Profile/global value transformers via the existing resolver.
        TransformerResolver.Resolve(new[] { tm }, _globalTransformers);

        tm.Seal();
        return tm;
    }

    // ---- Update-in-place delegates ----

    public bool TryGetUpdateDelegate(TypePair pair, out Delegate? del)
    {
        var found = _updatePairs.TryGetValue(pair, out var entry);
        del = entry?.Mapping;
        return found;
    }

    public Delegate GetOrCompileUpdate(TypePair pair, Func<TypePair, Delegate> compile)
    {
        if (_updatePairs.TryGetValue(pair, out var cached)) return cached.Mapping;
        return GetOrBuild(_updatePairs, pair, () => new PairEntry(compile(pair), NeedsContext(pair), isIdentity: false))!.Mapping;
    }

    /// <summary>The cached update-in-place entry for the pair, compiling it on first use.</summary>
    /// <exception cref="InvalidOperationException">No map is registered for the pair.</exception>
    public PairEntry GetUpdateEntry<TSource, TDestination>()
    {
        var pair = new TypePair(typeof(TSource), typeof(TDestination));
        return _updatePairs.TryGetValue(pair, out var entry) ? entry : AddUpdateEntry(pair);
    }

    private PairEntry AddUpdateEntry(TypePair pair) =>
        GetOrBuild(_updatePairs, pair, () => BuildUpdateEntry(pair))!;

    private PairEntry BuildUpdateEntry(TypePair pair)
    {
        var typeMap = GetTypeMap(pair)
            ?? throw new InvalidOperationException($"No map registered for {pair.Source.Name} -> {pair.Destination.Name}.");
        return new PairEntry(ExecutionPlanBuilder.BuildUpdate(typeMap, this).Compile(), NeedsContext(pair), isIdentity: false);
    }
}
