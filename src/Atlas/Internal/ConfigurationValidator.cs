using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace Atlas.Internal;

/// <summary>
/// Implements the <c>AssertConfigurationIsValid</c> algorithm from design §8. Pure: walks the
/// already-built <see cref="MapperRegistry"/> and reports every problem in one pass so the
/// developer sees them all at once.
/// </summary>
internal static class ConfigurationValidator
{
    public static void Validate(
        MapperRegistry registry,
        bool enumValidationEnabled = false,
        IServiceProvider? serviceProvider = null)
    {
        var errors = new List<ConfigurationError>();
        foreach (var tm in registry.AllTypeMaps)
        {
            if (tm.IsDynamic) continue;     // Atlas v2 #10 — dynamic TypeMaps are convention-only

            // Enum rules (always-on; covers per-value overrides, fallback, foot-gun guard).
            ValidateEnum(tm, errors);

            // Path rules (always-on; covers ForPath / mirrored unflatten paths).
            ValidatePaths(tm, errors);

            // Hook rules (always-on; covers BeforeMap/AfterMap action-type validation).
            ValidateHooks(tm, serviceProvider, errors);

            // NullSubstitute rules (always-on; unreachable + type-mismatch).
            ValidateNullSubstitutes(tm, errors);

            // PreserveReferences rules (Atlas v2 #11; reject PreserveReferences + ConvertUsing).
            ValidatePreserveReferences(tm, errors);

            // Strict-mode enum source-side coverage (Task 9).
            if (enumValidationEnabled)
                ValidateEnumStrict(tm, errors);

            // Inheritance rules (design §7.3).
            ValidateInheritance(tm, registry, errors);

            if (tm.MemberList == MemberList.None) continue;

            if (tm.CustomConverter is not null) continue;

            if (tm.MemberList == MemberList.Destination)
                ValidateDestination(tm, registry, errors);
            else
                ValidateSource(tm, registry, errors);
        }

        if (errors.Count > 0)
            throw new AtlasConfigurationException(errors);
    }

    private static void ValidateDestination(TypeMap tm, MapperRegistry registry, List<ConfigurationError> errors)
    {
        // A DestinationPath binding counts as covering its TOP intermediate (path[0])
        // for MemberList.Destination purposes — the user's intent with ForPath(d => d.Customer.Name)
        // is "I'm writing into Customer." Without this rule, every multi-level unflatten
        // would also produce a spurious "Customer unmapped" error.
        var coveredTopIntermediates = new HashSet<string>(
            tm.PropertyMaps
                .Where(p => p.DestinationPath is { Count: > 1 })
                .Select(p => p.DestinationPath![0].Name),
            StringComparer.Ordinal);

        var validated = new HashSet<PropertyMap>();
        foreach (var prop in GetWritableProperties(tm.DestinationType))
        {
            var pm = tm.PropertyMaps.FirstOrDefault(p =>
                string.Equals(p.Name, prop.Name, StringComparison.Ordinal));

            if (pm is null)
            {
                // Skip the spurious "unmapped" complaint when this top property is implicitly
                // covered by a multi-level DestinationPath binding (e.g., ForPath(d => d.Customer.Name)
                // covers Customer at the top level).
                if (coveredTopIntermediates.Contains(prop.Name)) continue;
                errors.Add(new ConfigurationError(
                    tm.SourceType, tm.DestinationType, prop.Name,
                    "No mapping configured for destination member."));
                continue;
            }

            validated.Add(pm);
            ValidateBinding(tm, pm, prop.Name, prop.PropertyType, coveredTopIntermediates, registry, errors);
        }

        ValidateConstructorParameters(tm, validated, coveredTopIntermediates, registry, errors);
    }

    private static void ValidateBinding(
        TypeMap tm,
        PropertyMap pm,
        string memberName,
        Type memberType,
        ISet<string> coveredTopIntermediates,
        MapperRegistry registry,
        List<ConfigurationError> errors)
    {
        if (!pm.IsResolved)
        {
            if (coveredTopIntermediates.Contains(memberName)) return;
            errors.Add(new ConfigurationError(
                tm.SourceType, tm.DestinationType, memberName,
                "Destination member is unmapped (no source path, constant, or Ignore)."));
            return;
        }

        if (pm.Ignored || pm.HasConstant) return;
        var srcType = ResolveSourceMemberType(pm);
        if (srcType is null || IsAssignmentLegal(srcType, memberType, registry)) return;
        errors.Add(new ConfigurationError(
            tm.SourceType, tm.DestinationType, memberName, DescribeIllegalAssignment(srcType, memberType)));
    }

    private static void ValidateConstructorParameters(
        TypeMap tm,
        ISet<PropertyMap> validated,
        ISet<string> coveredTopIntermediates,
        MapperRegistry registry,
        List<ConfigurationError> errors)
    {
        var ctor = SelectConstructorUsedByPlan(tm.DestinationType);
        if (ctor is null) return;

        foreach (var param in ctor.GetParameters())
        {
            var pm = tm.PropertyMaps.FirstOrDefault(p =>
                p.DestinationCtorParameter is not null
                && string.Equals(p.Name, param.Name, StringComparison.OrdinalIgnoreCase));
            if (pm is null || validated.Contains(pm)) continue;
            if (!pm.IsResolved && param.HasDefaultValue) continue;
            ValidateBinding(tm, pm, pm.Name, param.ParameterType, coveredTopIntermediates, registry, errors);
        }
    }

    internal static ConstructorInfo? SelectConstructorUsedByPlan(Type destinationType)
    {
        if (destinationType.GetConstructor(Type.EmptyTypes) is { IsPublic: true }) return null;
        return destinationType.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
            .OrderByDescending(c => c.GetParameters().Length)
            .FirstOrDefault();
    }

    private static void ValidateSource(TypeMap tm, MapperRegistry registry, List<ConfigurationError> errors)
    {
        var consumed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pm in tm.PropertyMaps)
        {
            if (pm.SourcePath is { Members.Count: > 0 } sp)
                consumed.Add(sp.Members[0].Name);
            if (pm.CustomExpression is not null && SourceMemberUsage.Collect(pm.CustomExpression, consumed))
                return;
        }

        foreach (var prop in GetReadableProperties(tm.SourceType))
        {
            if (consumed.Contains(prop.Name)) continue;
            errors.Add(new ConfigurationError(
                tm.SourceType, tm.DestinationType, prop.Name,
                "Source member is not consumed by any destination binding."));
        }
    }

    private static bool IsAssignmentLegal(Type src, Type dst, MapperRegistry registry)
    {
        if (dst.IsAssignableFrom(src)) return true;
        if (NumericConversions.HasImplicitConversion(src, dst)) return true;
        if (NullableConversions.IsConvertible(src, dst)) return true;
        if (EnumConversions.HasImplicitConversion(src, dst)) return true;
        if (registry.GetTypeMap(new TypePair(src, dst)) is not null) return true;
        return IsCollectionMappingLegal(src, dst, registry);
    }

    private static bool IsCollectionPair(Type src, Type dst) =>
        ExecutionPlanBuilder.IsCollection(src) && ExecutionPlanBuilder.IsCollection(dst);

    private static bool IsCollectionMappingLegal(Type src, Type dst, MapperRegistry registry)
    {
        if (!IsCollectionPair(src, dst) || !CollectionDestinations.CanBuild(dst)) return false;
        var srcElement = ExecutionPlanBuilder.GetEnumerableElementType(src);
        var dstElement = ExecutionPlanBuilder.GetEnumerableElementType(dst);
        return srcElement is not null && dstElement is not null && IsElementMappingLegal(srcElement, dstElement, registry);
    }

    private static bool IsElementMappingLegal(Type src, Type dst, MapperRegistry registry) =>
        src == dst
        || registry.GetTypeMap(new TypePair(src, dst)) is not null
        || IsCollectionMappingLegal(src, dst, registry);

    private static string DescribeIllegalAssignment(Type src, Type dst)
    {
        if (!IsCollectionPair(src, dst))
            return $"No registered map or implicit conversion from {src.Name} to {dst.Name}.";

        var srcElement = ExecutionPlanBuilder.GetEnumerableElementType(src);
        var dstElement = ExecutionPlanBuilder.GetEnumerableElementType(dst);
        if (srcElement is null || dstElement is null || !CollectionDestinations.CanBuild(dst))
            return CollectionDestinations.UnsupportedMessage(src, dst);

        return IsCollectionPair(srcElement, dstElement)
            ? DescribeIllegalAssignment(srcElement, dstElement)
            : $"No registered map from collection element {srcElement.Name} to {dstElement.Name}.";
    }

    private static IEnumerable<PropertyInfo> GetWritableProperties(Type t) =>
        t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.SetMethod is { IsPublic: true } && p.GetIndexParameters().Length == 0);

    private static IEnumerable<PropertyInfo> GetReadableProperties(Type t) =>
        t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetMethod is { IsPublic: true } && p.GetIndexParameters().Length == 0);

    private static void ValidateEnum(TypeMap tm, List<ConfigurationError> errors)
    {
        if (tm.EnumConfig is null) return;
        var cfg = tm.EnumConfig;
        var srcType = tm.SourceType;
        var dstType = tm.DestinationType;

        // Rule: PerValueOverrides keys must be defined on srcType / dstType.
        foreach (var (src, dst) in cfg.PerValueOverrides)
        {
            if (srcType.IsEnum && !Enum.IsDefined(srcType, src))
                errors.Add(new ConfigurationError(
                    srcType, dstType, "(MapValue)",
                    $"MapValue source value '{src}' is not defined on {srcType.Name}."));
            if (dstType.IsEnum && !Enum.IsDefined(dstType, dst))
                errors.Add(new ConfigurationError(
                    srcType, dstType, "(MapValue)",
                    $"MapValue destination value '{dst}' is not defined on {dstType.Name}."));
        }

        // Rule: IgnoredSourceValues entries must be defined on srcType.
        foreach (var src in cfg.IgnoredSourceValues)
        {
            if (srcType.IsEnum && !Enum.IsDefined(srcType, src))
                errors.Add(new ConfigurationError(
                    srcType, dstType, "(Ignore)",
                    $"Ignore source value '{src}' is not defined on {srcType.Name}."));
        }

        // Rule: Fallback must be defined on dstType.
        if (cfg.HasFallback && dstType.IsEnum)
        {
            if (!Enum.IsDefined(dstType, cfg.FallbackValue!))
                errors.Add(new ConfigurationError(
                    srcType, dstType, "(WithFallback)",
                    $"WithFallback value '{cfg.FallbackValue}' is not defined on {dstType.Name}."));
        }

        // Rule: foot-gun guard — Ignore + undefined default(dstType).
        if (cfg.IgnoredSourceValues.Count > 0 && dstType.IsEnum)
        {
            var defaultDst = Activator.CreateInstance(dstType)!;
            if (!Enum.IsDefined(dstType, defaultDst))
                errors.Add(new ConfigurationError(
                    srcType, dstType, "(Ignore)",
                    $"Ignore() would produce default({dstType.Name}) which is not a defined enum value (zero value undefined). Use MapValue with an explicit destination instead."));
        }
    }

    private static void ValidateEnumStrict(TypeMap tm, List<ConfigurationError> errors)
    {
        // Strict mode applies only to typemaps where BOTH sides are enum types.
        // (Auto-conversions at the property level — enum→string, string→enum, etc. — are not
        // validated here; they're not registered typemaps.)
        if (!tm.SourceType.IsEnum || !tm.DestinationType.IsEnum) return;

        var cfg = tm.EnumConfig ?? new EnumMapConfig();   // null → use defaults (ByValue)
        var uncovered = new List<object>();

        foreach (var definedSrc in Enum.GetValues(tm.SourceType))
        {
            var action = EnumResolver.Resolve(definedSrc, cfg, tm.SourceType, tm.DestinationType);
            if (action.Kind == EnumResolver.ActionKind.Throw)
                uncovered.Add(definedSrc);
        }

        if (uncovered.Count > 0)
        {
            var list = string.Join(", ", uncovered);
            errors.Add(new ConfigurationError(
                tm.SourceType, tm.DestinationType, "(strict)",
                $"Strict enum validation: source values [{list}] have no mapping. Declare MapValue / Ignore for each, or WithFallback for a catch-all."));
        }
    }

    private static void ValidatePaths(TypeMap tm, List<ConfigurationError> errors)
    {
        foreach (var pm in tm.PropertyMaps)
        {
            if (pm.DestinationPath is null || pm.DestinationPath.Count < 2) continue;
            var path = pm.DestinationPath;

            // Walk all intermediates (path[0..^2]):
            //  - Each intermediate property must have a setter (we will assign path[i] = path[i] ?? new T()).
            //  - Each intermediate's PropertyType must have a public parameterless ctor (Expression.New(ctor)).
            for (int i = 0; i < path.Count - 1; i++)
            {
                var intermediate = path[i];
                if (intermediate.SetMethod is not { IsPublic: true })
                {
                    errors.Add(new ConfigurationError(
                        tm.SourceType, tm.DestinationType, pm.Name,
                        $"Cannot unflatten through {intermediate.DeclaringType?.Name}.{intermediate.Name}: property has no public setter."));
                    continue;
                }

                var ctor = intermediate.PropertyType.GetConstructor(Type.EmptyTypes);
                if (ctor is null)
                {
                    errors.Add(new ConfigurationError(
                        tm.SourceType, tm.DestinationType, pm.Name,
                        $"Cannot unflatten path {pm.Name}: intermediate type {intermediate.PropertyType.Name} has no public parameterless constructor."));
                }
            }

            // Leaf must have a setter (mirrors existing ForMember invariant).
            var leaf = path[^1];
            if (leaf.SetMethod is not { IsPublic: true })
            {
                errors.Add(new ConfigurationError(
                    tm.SourceType, tm.DestinationType, pm.Name,
                    $"Cannot write to leaf {leaf.DeclaringType?.Name}.{leaf.Name}: property has no public setter."));
            }
        }
    }

    private static void ValidateHooks(TypeMap tm, IServiceProvider? sp, List<ConfigurationError> errors)
    {
        foreach (var entry in tm.BeforeHooks.Concat(tm.AfterHooks))
        {
            if (entry.ActionType is null) continue;   // lambda entries are always valid

            var actionType = entry.ActionType;

            // 1. Interface implementation check.
            var expectedInterface = typeof(IMappingAction<,>).MakeGenericType(tm.SourceType, tm.DestinationType);
            if (!expectedInterface.IsAssignableFrom(actionType))
            {
                errors.Add(new ConfigurationError(
                    tm.SourceType, tm.DestinationType, "(BeforeMap/AfterMap)",
                    $"Action type {actionType.Name} does not implement IMappingAction<{tm.SourceType.Name}, {tm.DestinationType.Name}>."));
                continue;
            }

            // 2. Eager construction check.
            try
            {
                _ = sp is not null
                    ? ActivatorUtilities.CreateInstance(sp, actionType)
                    : Activator.CreateInstance(actionType);
            }
            catch (Exception ex)
            {
                errors.Add(new ConfigurationError(
                    tm.SourceType, tm.DestinationType, "(BeforeMap/AfterMap)",
                    $"Action type {actionType.Name} construction failed: {ex.Message}. " +
                    "When Atlas is used without the DI extension, the action must have a public parameterless constructor. " +
                    "When using DI, ensure all constructor dependencies are registered as singleton or transient (scoped services are not supported)."));
            }
        }
    }

    private static void ValidateInheritance(TypeMap tm, MapperRegistry registry, List<ConfigurationError> errors)
    {
        // Rule 1: abstract type without any Include is unreachable.
        if ((tm.SourceType.IsAbstract || tm.DestinationType.IsAbstract) && tm.IncludedDerived.Count == 0)
        {
            errors.Add(new ConfigurationError(
                tm.SourceType, tm.DestinationType, "(map)",
                "Abstract type used without any Include — map is unreachable."));
        }

        // Rule 2: each Include must point at a registered map.
        foreach (var derivedPair in tm.IncludedDerived)
        {
            if (registry.GetTypeMap(derivedPair) is null)
            {
                errors.Add(new ConfigurationError(
                    tm.SourceType, tm.DestinationType, "(include)",
                    $"Include declares {derivedPair.Source.Name} -> {derivedPair.Destination.Name} but no such map is registered."));
            }
        }

        // Rule 3: each Include's types must derive from the base map's types.
        foreach (var derivedPair in tm.IncludedDerived)
        {
            if (!tm.SourceType.IsAssignableFrom(derivedPair.Source) ||
                !tm.DestinationType.IsAssignableFrom(derivedPair.Destination))
            {
                errors.Add(new ConfigurationError(
                    tm.SourceType, tm.DestinationType, "(include)",
                    $"Include's source/destination type ({derivedPair.Source.Name} -> {derivedPair.Destination.Name}) does not derive from the base map's source/destination type."));
            }
        }

        // Rule 4: each IncludeBase must point at a registered map.
        foreach (var basePair in tm.IncludedBases)
        {
            if (registry.GetTypeMap(basePair) is null)
            {
                errors.Add(new ConfigurationError(
                    tm.SourceType, tm.DestinationType, "(include-base)",
                    $"IncludeBase references {basePair.Source.Name} -> {basePair.Destination.Name} but no such map is registered."));
            }
        }
    }

    private static void ValidateNullSubstitutes(TypeMap tm, List<ConfigurationError> errors)
    {
        foreach (var pm in tm.PropertyMaps)
        {
            if (pm.NullSubstitute is null) continue;
            if (pm.Ignored) continue;          // ignored members don't reach codegen
            if (pm.HasConstant) continue;      // literal MapFrom can never be null

            var sourceType = ResolveSourceMemberType(pm);
            if (sourceType is null) continue;  // unresolved — covered by other validator rules

            // Rule 1 — Unreachable: non-nullable value type can never be null.
            if (sourceType.IsValueType && Nullable.GetUnderlyingType(sourceType) is null)
            {
                errors.Add(new ConfigurationError(
                    tm.SourceType, tm.DestinationType, pm.Name,
                    $"NullSubstitute on member '{pm.Name}' is unreachable: source member type " +
                    $"{FormatSourceTypeName(sourceType)} is a non-nullable value type and cannot be null."));
                continue;
            }

            // Rule 2 — Type mismatch: substitute must be assignable to source type.
            var substituteType = pm.NullSubstitute.Body.Type;
            var underlyingSourceType = Nullable.GetUnderlyingType(sourceType) ?? sourceType;

            if (!underlyingSourceType.IsAssignableFrom(substituteType)
                && !sourceType.IsAssignableFrom(substituteType)
                && !NumericConversions.HasImplicitConversion(substituteType, underlyingSourceType))
            {
                errors.Add(new ConfigurationError(
                    tm.SourceType, tm.DestinationType, pm.Name,
                    $"NullSubstitute on member '{pm.Name}' has type {substituteType.Name} " +
                    $"which is not assignable to source-member type {FormatSourceTypeName(sourceType)}."));
            }
        }
    }

    private static Type? ResolveSourceMemberType(PropertyMap pm)
    {
        if (pm.CustomExpression is not null) return pm.CustomExpression.Body.Type;
        if (pm.SourcePath is { Members.Count: > 0 } sp) return sp.Members[^1].PropertyType;
        return null;
    }

    private static string FormatSourceTypeName(Type sourceType)
    {
        var underlying = Nullable.GetUnderlyingType(sourceType);
        return underlying is not null ? $"{underlying.Name}?" : sourceType.Name;
    }

    private static void ValidatePreserveReferences(TypeMap tm, List<ConfigurationError> errors)
    {
        if (!tm.PreserveReferences) return;

        if (tm.CustomConverter is not null)
        {
            errors.Add(new ConfigurationError(
                tm.SourceType, tm.DestinationType, "(PreserveReferences)",
                $"TypeMap {tm.SourceType.Name} → {tm.DestinationType.Name} has both PreserveReferences " +
                $"and ConvertUsing. These are incompatible: ConvertUsing replaces the mapping body, " +
                "leaving no member-emit pipeline for the cycle-cache to wrap. Remove one of the two " +
                "registrations. (Atlas v2 #11 — see docs/Atlas-Design-ReferenceHandling.md §6.1.)"));
        }
    }
}
