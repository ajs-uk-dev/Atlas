using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace Atlas.Internal;

/// <summary>
/// Discovers <see cref="MapAttribute"/>-decorated types in scanned assemblies and registers
/// each into the configuration via the same fluent calls a hand-written profile would make.
/// See <c>docs/Atlas-Design-AttributeConfig.md</c> §4.1 / §5.
/// </summary>
internal static class AttributeScanner
{
    private static readonly MethodInfo CreateMapOpenMethodInfo =
        typeof(MapperConfigurationExpression)
            .GetMethods()
            .Single(m => m.Name == nameof(MapperConfigurationExpression.CreateMap)
                      && m.IsGenericMethodDefinition
                      && m.GetParameters().Length == 1
                      && m.GetParameters()[0].ParameterType == typeof(MemberList));

    private static readonly MethodInfo CreateCallbackMethod =
        typeof(AttributeScanner).GetMethod(nameof(CreateOptionsCallback), BindingFlags.NonPublic | BindingFlags.Static)!;

    private const string IgnoreMethodName =
        nameof(Atlas.Configuration.IMemberConfigurationExpression<object, object, object>.Ignore);

    private const string MapFromMethodName =
        nameof(Atlas.Configuration.IMemberConfigurationExpression<object, object, object>.MapFrom);

    private const string NullSubstituteMethodName =
        nameof(Atlas.Configuration.IMemberConfigurationExpression<object, object, object>.NullSubstitute);

    /// <summary>
    /// Top-level entry point. Enumerates every <see cref="MapAttribute"/>-decorated type and
    /// processes each. Decorated types that are not publicly accessible raise a clear error
    /// rather than being silently skipped; nested PUBLIC types are discovered and mapped.
    /// Errors are accumulated; a fatal duplicate-pair throws immediately.
    /// </summary>
    public static void Discover(Assembly assembly, MapperConfigurationExpression cfg)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(cfg);

        var errors = new List<ConfigurationError>();
        foreach (var type in assembly.GetTypes())
        {
            var attr = type.GetCustomAttribute<MapAttribute>(inherit: false);
            if (attr is null)
                continue; // undecorated — ignore (the vast majority of types)

            if (!IsPubliclyAccessible(type))
            {
                // Previously these were silently skipped. Surface a clear error so a [Map] that
                // can never be discovered doesn't vanish without explanation.
                errors.Add(new(attr.SourceType, type, "(register)",
                    $"[Map] on '{type.Name}' — attribute-mapped types must be public. " +
                    $"'{type.Name}' is {(type.IsNested ? "a non-public nested type" : "non-public")}; " +
                    $"make it (and any enclosing types) public, or register the pair via a profile with cfg.CreateMap."));
                continue;
            }

            ProcessMapType(type, cfg, errors);
        }

        if (errors.Count > 0)
            throw new AtlasConfigurationException(errors);
    }

    /// <summary>
    /// True when <paramref name="t"/> is a non-abstract class decorated with
    /// <see cref="MapAttribute"/> that is publicly reachable by generated mapping code —
    /// i.e. top-level public OR a public type nested in public type(s). Static classes
    /// (encoded as <c>IsAbstract &amp;&amp; IsSealed</c>) are excluded via the abstract check.
    /// </summary>
    public static bool IsAttributeMapCandidate(Type t)
    {
        return t.IsClass
            && !t.IsAbstract
            && IsPubliclyAccessible(t)
            && t.GetCustomAttribute<MapAttribute>(inherit: false) is not null;
    }

    /// <summary>
    /// True when <paramref name="t"/> and every enclosing type are public — i.e. the type is
    /// reachable by generated mapping code. Covers top-level public types and public types
    /// nested (at any depth) inside public types.
    /// </summary>
    internal static bool IsPubliclyAccessible(Type t)
    {
        while (t.IsNested)
        {
            if (!t.IsNestedPublic)
                return false;
            t = t.DeclaringType!;
        }
        return t.IsPublic;
    }

    /// <summary>
    /// Translates one [Map]-decorated type into fluent calls. Validation (Task 3) is
    /// applied first; invalid registrations accumulate errors and return early.
    /// CreateMap + member attribute application + class-level flags land in Tasks 5/6/7/8.
    /// </summary>
    private static void ProcessMapType(Type decoratedType, MapperConfigurationExpression cfg, List<ConfigurationError> errors)
    {
        var attr = decoratedType.GetCustomAttribute<MapAttribute>(inherit: false)!;
        if (!ValidateMapTarget(decoratedType, attr, errors))
            return;

        var srcType = attr.SourceType;
        var attributeOrigin = $"[Map(typeof({srcType.Name}))] on {decoratedType.Name}";

        // Check for duplicate before calling CreateMap so the conflict error names the
        // attribute as the incoming (new) registration origin — not a synthesised CreateMap<> call.
        // Accumulate (not immediate throw) so all other types in the scan complete first.
        var existing = cfg.TryGetTypeMap(new TypePair(srcType, decoratedType));
        if (existing is not null)
        {
            errors.Add(new(srcType, decoratedType, "(register)",
                $"Type pair ({srcType.Name}, {decoratedType.Name}) is registered twice: " +
                $"{existing.RegistrationOrigin} and {attributeOrigin}. " +
                $"Pick one — every (TSource, TDestination) pair must have a single registration."));
            return;
        }

        var mappingExpression = InvokeCreateMap(cfg, srcType, decoratedType, attr.MemberList);
        SetRegistrationOrigin(cfg, srcType, decoratedType, attributeOrigin);

        ApplyMemberAttributes(cfg, mappingExpression, srcType, decoratedType, errors);

        ApplyClassLevelFlags(mappingExpression, srcType, decoratedType, attr);
    }

    private static object InvokeCreateMap(MapperConfigurationExpression cfg, Type srcType, Type dstType, MemberList memberList)
    {
        var createMapClosed = CreateMapOpenMethodInfo.MakeGenericMethod(srcType, dstType);
        return InvokeAndUnwrap(createMapClosed, cfg, [memberList])!;
    }

    /// <summary>
    /// Invokes <paramref name="method"/> via reflection and unwraps any
    /// <see cref="TargetInvocationException"/> that wraps an <see cref="AtlasConfigurationException"/>,
    /// re-throwing the inner exception with its original stack trace preserved.
    /// All four reflection-invoke sites in this class route through this helper so that
    /// callers always see a clean <see cref="AtlasConfigurationException"/> rather than a
    /// <see cref="TargetInvocationException"/> wrapper.
    /// </summary>
    private static object? InvokeAndUnwrap(MethodInfo method, object target, object?[]? args)
    {
        try
        {
            return method.Invoke(target, args);
        }
        catch (TargetInvocationException tie) when (tie.InnerException is AtlasConfigurationException acex)
        {
            ExceptionDispatchInfo.Capture(acex).Throw();
            throw; // unreachable
        }
    }

    /// <summary>
    /// Sets <see cref="TypeMap.RegistrationOrigin"/> on the just-created TypeMap so error messages
    /// for duplicate-pair conflicts cite the attribute source rather than a synthesized fluent call.
    /// </summary>
    private static void SetRegistrationOrigin(MapperConfigurationExpression cfg, Type srcType, Type dstType, string origin)
    {
        var tm = cfg.TryGetTypeMap(new TypePair(srcType, dstType));
        if (tm is not null)
        {
            tm.RegistrationOrigin = origin;
        }
    }

    /// <summary>
    /// Iterates destination properties and applies [Skip] / [From] / [DefaultWhenNull]
    /// per-property via reflection-built ForMember invocations. See design §5.4.
    /// </summary>
    private static void ApplyMemberAttributes(
        MapperConfigurationExpression cfg, object mappingExpression, Type srcType, Type dstType, List<ConfigurationError> errors)
    {
        var imappingExprClosed = typeof(Atlas.Configuration.IMappingExpression<,>).MakeGenericType(srcType, dstType);
        var forMemberOpen = imappingExprClosed.GetMethods()
            .Single(m => m.Name == nameof(Atlas.Configuration.IMappingExpression<object, object>.ForMember)
                      && m.IsGenericMethodDefinition);
        var conventions = new ConventionOptions(
            cfg.SourceMemberNamingConvention, cfg.DestinationMemberNamingConvention, cfg.CaseSensitive);

        foreach (var prop in dstType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var memberConfigType = typeof(Atlas.Configuration.IMemberConfigurationExpression<,,>)
                .MakeGenericType(srcType, dstType, prop.PropertyType);
            var target = new MemberTarget(mappingExpression, forMemberOpen, srcType, dstType, prop, memberConfigType);

            if (NeedsConventionResolvedSource(prop, srcType))
            {
                DeferNullSubstitute(cfg, target);
                continue;
            }

            var operations = BuildMemberOperations(prop, srcType, dstType, memberConfigType, conventions, errors);
            if (operations.Count > 0)
                target.ApplyOperations(operations);
        }
    }

    private sealed record MemberTarget(
        object MappingExpression,
        MethodInfo ForMemberOpen,
        Type SourceType,
        Type DestinationType,
        PropertyInfo Property,
        Type MemberConfigType)
    {
        public void ApplyOperations(List<Action<object>> operations)
        {
            var dstParam = Expression.Parameter(DestinationType, "d");
            var funcType = typeof(Func<,>).MakeGenericType(DestinationType, Property.PropertyType);
            var selector = Expression.Lambda(funcType, Expression.Property(dstParam, Property), dstParam);
            var optionsCallback = CreateCallbackMethod
                .MakeGenericMethod(SourceType, DestinationType, Property.PropertyType)
                .Invoke(null, [operations])!;

            var forMemberClosed = ForMemberOpen.MakeGenericMethod(Property.PropertyType);
            InvokeAndUnwrap(forMemberClosed, MappingExpression, [selector, optionsCallback]);
        }
    }

    private static bool NeedsConventionResolvedSource(PropertyInfo prop, Type srcType) =>
        prop.GetCustomAttribute<DefaultWhenNullAttribute>(inherit: false) is not null
        && prop.GetCustomAttribute<SkipAttribute>(inherit: false) is null
        && prop.GetCustomAttribute<FromAttribute>(inherit: false) is null
        && BuildExactNameSourceExpression(srcType, prop) is null;

    private static void DeferNullSubstitute(MapperConfigurationExpression cfg, MemberTarget target)
    {
        var attribute = target.Property.GetCustomAttribute<DefaultWhenNullAttribute>(inherit: false)!;
        cfg.AddDeferredBinding((configurationOptions, errors) =>
        {
            var profile = cfg.TryGetTypeMap(new TypePair(target.SourceType, target.DestinationType))?.OriginatingProfile;
            var request = new NullSubstituteRequest(
                attribute, target.Property, target.SourceType, target.DestinationType, target.MemberConfigType,
                ConventionEngine.ApplyProfile(configurationOptions, profile));
            var operations = new List<Action<object>>();
            AddNullSubstituteOperations(request, null, operations, errors);
            if (operations.Count > 0)
                target.ApplyOperations(operations);
        });
    }

    private static Action<Atlas.Configuration.IMemberConfigurationExpression<TSrc, TDst, TMember>>
        CreateOptionsCallback<TSrc, TDst, TMember>(IReadOnlyList<Action<object>> operations) =>
        options =>
        {
            foreach (var operation in operations)
                operation(options);
        };

    private static List<Action<object>> BuildMemberOperations(
        PropertyInfo prop, Type srcType, Type dstType, Type memberConfigType,
        ConventionOptions conventions, List<ConfigurationError> errors)
    {
        var operations = new List<Action<object>>();

        if (prop.GetCustomAttribute<SkipAttribute>(inherit: false) is not null)
        {
            // [Skip] short-circuits — emit only Ignore() and ignore other attributes on this property.
            operations.Add(IgnoreOperation(memberConfigType));
            return operations;
        }

        var fromAttribute = prop.GetCustomAttribute<FromAttribute>(inherit: false);
        var nullSubstitute = prop.GetCustomAttribute<DefaultWhenNullAttribute>(inherit: false);

        Type? sourceMemberType = null;
        if (fromAttribute is not null)
        {
            var sourceLambda = BuildSourcePathExpression(srcType, fromAttribute.MemberName,
                prop.Name, dstType, errors, out sourceMemberType);
            if (sourceLambda is not null && sourceMemberType is not null)
                operations.Add(MapFromOperation(memberConfigType, sourceLambda, sourceMemberType));
        }

        if (nullSubstitute is not null && !(fromAttribute is not null && sourceMemberType is null))
        {
            var request = new NullSubstituteRequest(nullSubstitute, prop, srcType, dstType, memberConfigType, conventions);
            AddNullSubstituteOperations(request, sourceMemberType, operations, errors);
        }

        return operations;
    }

    private static Action<object> IgnoreOperation(Type memberConfigType)
    {
        var ignoreMethod = memberConfigType.GetMethod(IgnoreMethodName, Type.EmptyTypes)!;
        return options => InvokeAndUnwrap(ignoreMethod, options, null);
    }

    private sealed record NullSubstituteRequest(
        DefaultWhenNullAttribute Attribute,
        PropertyInfo Property,
        Type SourceType,
        Type DestinationType,
        Type MemberConfigType,
        ConventionOptions Conventions);

    private static void AddNullSubstituteOperations(
        NullSubstituteRequest request,
        Type? sourceMemberType,
        List<Action<object>> operations,
        List<ConfigurationError> errors)
    {
        var resolvedSourceType = sourceMemberType;
        LambdaExpression? conventionSourceLambda = null;
        if (resolvedSourceType is null)
        {
            conventionSourceLambda = BuildConventionSourcePathExpression(request.SourceType, request.Property, request.Conventions);
            if (conventionSourceLambda is null)
            {
                errors.Add(NoConventionSourceError(request));
                return;
            }
            resolvedSourceType = conventionSourceLambda.ReturnType;
        }

        var constantValue = request.Attribute.ConstantValue;
        if (!ValidateNullSubstituteCompatibility(resolvedSourceType, constantValue,
                request.SourceType, request.DestinationType, request.Property.Name, errors))
            return;

        // The convention engine skips members with an explicit binding, so one needs a source expression.
        if (conventionSourceLambda is not null)
            operations.Add(MapFromOperation(request.MemberConfigType, conventionSourceLambda, resolvedSourceType));

        operations.Add(NullSubstituteOperation(request.MemberConfigType, resolvedSourceType, constantValue));
    }

    private static Action<object> NullSubstituteOperation(Type memberConfigType, Type sourceMemberType, object constantValue)
    {
        var constantOverloadClosed = memberConfigType.GetMethods()
            .Single(m => m.Name == NullSubstituteMethodName
                      && m.IsGenericMethodDefinition
                      && m.GetParameters().Length == 1
                      && !m.GetParameters()[0].ParameterType.IsGenericType)
            .MakeGenericMethod(sourceMemberType);
        var convertedConstant = ConvertAttributeConstant(constantValue, sourceMemberType);
        return options => InvokeAndUnwrap(constantOverloadClosed, options, [convertedConstant]);
    }

    private static ConfigurationError NoConventionSourceError(NullSubstituteRequest request) =>
        new(request.SourceType, request.DestinationType, request.Property.Name,
            $"[DefaultWhenNull({FormatConstant(request.Attribute.ConstantValue)})] on " +
            $"'{request.DestinationType.Name}.{request.Property.Name}' — no source member on " +
            $"'{request.SourceType.Name}' matches '{request.Property.Name}' by convention. " +
            $"Add [From(\"...\")] to name the source member, or remove the attribute.");

    private static Action<object> MapFromOperation(Type memberConfigType, LambdaExpression sourceLambda, Type sourceMemberType)
    {
        var mapFromClosed = memberConfigType.GetMethods()
            .Single(m => m.Name == MapFromMethodName
                      && m.IsGenericMethodDefinition
                      && m.GetParameters().Length == 1
                      && m.GetParameters()[0].ParameterType.IsGenericType
                      && m.GetParameters()[0].ParameterType.GetGenericTypeDefinition() == typeof(Expression<>))
            .MakeGenericMethod(sourceMemberType);
        return options => InvokeAndUnwrap(mapFromClosed, options, [sourceLambda]);
    }

    /// <summary>
    /// Builds a <c>Func&lt;TSrc, TMember&gt;</c> lambda for the source member the naming
    /// conventions resolve for <paramref name="destProp"/>: an exact-name public property or
    /// field first, then the convention engine (naming conventions, flattening).
    /// Returns <c>null</c> if no member is found.
    /// </summary>
    private static LambdaExpression? BuildConventionSourcePathExpression(
        Type srcType, PropertyInfo destProp, ConventionOptions conventions)
    {
        var exact = BuildExactNameSourceExpression(srcType, destProp);
        if (exact is not null) return exact;

        var path = ConventionEngine.TryResolve(srcType, destProp, conventions);
        return path is null ? null : BuildNullSafePathExpression(srcType, path.Members);
    }

    private static LambdaExpression BuildNullSafePathExpression(Type srcType, IReadOnlyList<PropertyInfo> members)
    {
        var srcParam = Expression.Parameter(srcType, "s");
        Expression current = srcParam;
        foreach (var member in members)
        {
            var access = Expression.Property(current, member);
            current = !current.Type.IsValueType && current != srcParam
                ? Expression.Condition(
                    Expression.ReferenceEqual(current, Expression.Constant(null, current.Type)),
                    Expression.Default(access.Type),
                    access)
                : access;
        }
        var funcType = typeof(Func<,>).MakeGenericType(srcType, current.Type);
        return Expression.Lambda(funcType, current, srcParam);
    }

    private static LambdaExpression? BuildExactNameSourceExpression(Type srcType, PropertyInfo destProp)
    {
        var srcParam = Expression.Parameter(srcType, "s");

        var srcProp = srcType.GetProperty(destProp.Name, BindingFlags.Public | BindingFlags.Instance);
        if (srcProp is not null && srcProp.CanRead)
        {
            var memberAccess = Expression.Property(srcParam, srcProp);
            var funcType = typeof(Func<,>).MakeGenericType(srcType, srcProp.PropertyType);
            return Expression.Lambda(funcType, memberAccess, srcParam);
        }

        var srcField = srcType.GetField(destProp.Name, BindingFlags.Public | BindingFlags.Instance);
        if (srcField is not null)
        {
            var memberAccess = Expression.Field(srcParam, srcField);
            var funcType = typeof(Func<,>).MakeGenericType(srcType, srcField.FieldType);
            return Expression.Lambda(funcType, memberAccess, srcParam);
        }

        return null;
    }

    /// <summary>
    /// Eager validator for [DefaultWhenNull] per design §6 rules 5 &amp; 6. Returns true
    /// if the substitute is compatible; appends a structured error and returns false
    /// otherwise.
    /// </summary>
    private static bool ValidateNullSubstituteCompatibility(
        Type sourceMemberType, object constantValue,
        Type srcType, Type dstType, string destMemberName,
        List<ConfigurationError> errors)
    {
        // Rule 6: source must be reference type or Nullable<T>.
        var underlying = Nullable.GetUnderlyingType(sourceMemberType);
        var isReferenceType = !sourceMemberType.IsValueType;
        var isNullable = underlying is not null;

        if (!isReferenceType && !isNullable)
        {
            errors.Add(new(srcType, dstType, destMemberName,
                $"[DefaultWhenNull({FormatConstant(constantValue)})] on '{dstType.Name}.{destMemberName}' — " +
                $"source-member type '{sourceMemberType.Name}' is non-nullable; the substitute is unreachable. " +
                $"Use a different default mechanism or remove the attribute."));
            return false;
        }

        // Rule 5: substitute must be assignable to source-member type (or its underlying type for Nullable<T>).
        var targetType = underlying ?? sourceMemberType;
        var constantType = constantValue.GetType();

        if (!targetType.IsAssignableFrom(constantType))
        {
            // Allow numeric coercion (matches existing fluent NullSubstitute behavior).
            if (!IsNumericallyCoercible(constantType, targetType))
            {
                errors.Add(new(srcType, dstType, destMemberName,
                    $"[DefaultWhenNull({FormatConstant(constantValue)})] on '{dstType.Name}.{destMemberName}' — " +
                    $"substitute type '{constantType.Name}' is not assignable to source-member type " +
                    $"'{(isNullable ? $"Nullable<{targetType.Name}>" : targetType.Name)}'."));
                return false;
            }
        }

        return true;
    }

    private static bool IsNumericallyCoercible(Type from, Type to)
    {
        return Atlas.Internal.NumericConversions.HasImplicitConversion(from, to);
    }

    private static object ConvertAttributeConstant(object value, Type targetType)
    {
        var underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;
        if (underlying.IsAssignableFrom(value.GetType())) return value;
        return Convert.ChangeType(value, underlying);
    }

    private static string FormatConstant(object? value)
    {
        return value switch
        {
            string s => $"\"{s}\"",
            char c => $"'{c}'",
            null => "null",
            _ => value.ToString() ?? "?"
        };
    }

    private static void ApplyClassLevelFlags(object mappingExpression, Type srcType, Type dstType, MapAttribute attr)
    {
        var imappingExprClosed = typeof(Atlas.Configuration.IMappingExpression<,>).MakeGenericType(srcType, dstType);

        if (attr.PreserveReferences)
        {
            var method = imappingExprClosed.GetMethod(
                nameof(Atlas.Configuration.IMappingExpression<object, object>.PreserveReferences),
                Type.EmptyTypes)!;
            InvokeAndUnwrap(method, mappingExpression, null);
        }

        if (attr.ReverseMap)
        {
            var method = imappingExprClosed.GetMethod(
                nameof(Atlas.Configuration.IMappingExpression<object, object>.ReverseMap),
                [typeof(MemberList)])!;
            InvokeAndUnwrap(method, mappingExpression, [MemberList.None]);
        }
    }

    /// <summary>
    /// Validates the [Map] decorated type and its source type against §6 rules 1-3.
    /// Adds a <see cref="ConfigurationError"/> for each violation and returns false if any
    /// violation is found. Returns true when the pair is valid.
    /// </summary>
    private static bool ValidateMapTarget(Type decoratedType, MapAttribute attr, List<ConfigurationError> errors)
    {
        var srcType = attr.SourceType;
        var dstType = decoratedType;

        // Rule: dest is open-generic
        if (dstType.IsGenericTypeDefinition || dstType.ContainsGenericParameters)
        {
            errors.Add(new(srcType, dstType, "(register)",
                $"[Map] applied to open-generic type '{FormatTypeName(dstType)}'. " +
                $"Use cfg.CreateMap(typeof(Source<>), typeof(Dest<>)) for open-generic registrations."));
            return false;
        }

        // Rule: dest is enum (defense in depth; AttributeUsage(Class) usually catches at compile)
        if (dstType.IsEnum)
        {
            errors.Add(new(srcType, dstType, "(register)",
                $"[Map] applied to enum '{dstType.Name}'. Use cfg.CreateMap<TSrcEnum, {dstType.Name}>().MapByName() (or similar) for enum-to-enum mappings."));
            return false;
        }

        // Rule: dest is interface (filter usually catches; defense in depth)
        if (dstType.IsInterface)
        {
            errors.Add(new(srcType, dstType, "(register)",
                $"[Map] applied to interface '{dstType.Name}'. Atlas cannot instantiate interfaces; use a concrete destination type."));
            return false;
        }

        // Rule: dest is static (encoded as IsAbstract && IsSealed in CLR)
        if (dstType is { IsAbstract: true, IsSealed: true })
        {
            errors.Add(new(srcType, dstType, "(register)",
                $"[Map] applied to static type '{dstType.Name}'. Static types cannot be mapping destinations."));
            return false;
        }

        // Rule: dest is abstract (filter usually catches; defense in depth — IsAbstract without IsSealed)
        if (dstType.IsAbstract)
        {
            errors.Add(new(srcType, dstType, "(register)",
                $"[Map] applied to abstract type '{dstType.Name}'. Atlas cannot instantiate abstract destinations."));
            return false;
        }

        // Rule: source is open-generic
        if (srcType.IsGenericTypeDefinition)
        {
            errors.Add(new(srcType, dstType, "(register)",
                $"[Map] on '{dstType.Name}' specifies open-generic source type '{FormatTypeName(srcType)}'. " +
                $"Open generics use cfg.CreateMap(typeof(Source<>), typeof(Dest<>)) — " +
                $"attribute syntax is not supported for open generics."));
            return false;
        }

        // Rule: source is a recognized dynamic shape
        if (DynamicShape.IsDynamicShape(srcType))
        {
            errors.Add(new(srcType, dstType, "(register)",
                $"[Map] on '{dstType.Name}' specifies a recognized dynamic shape ('{FormatTypeName(srcType)}'). " +
                $"Dynamic mapping is convention-only and requires no registration — remove the attribute and call mapper.Map<{dstType.Name}>(dictInstance) directly. " +
                $"To explicitly register a non-dynamic mapping for this pair, use cfg.CreateMap<{FormatTypeName(srcType)}, {dstType.Name}>() in a profile."));
            return false;
        }

        return true;
    }

    private static string FormatTypeName(Type t)
    {
        var keyword = CSharpKeywordFor(t);
        if (keyword is not null) return keyword;
        if (!t.IsGenericType) return t.Name;
        var name = t.Name;
        var tickIdx = name.IndexOf('`');
        if (tickIdx >= 0) name = name[..tickIdx];
        if (t.IsGenericTypeDefinition) return $"{name}<>";
        var args = string.Join(", ", t.GetGenericArguments().Select(FormatTypeName));
        return $"{name}<{args}>";
    }

    private static string? CSharpKeywordFor(Type t)
    {
        if (t == typeof(string)) return "string";
        if (t == typeof(object)) return "object";
        if (t == typeof(bool)) return "bool";
        if (t == typeof(byte)) return "byte";
        if (t == typeof(sbyte)) return "sbyte";
        if (t == typeof(short)) return "short";
        if (t == typeof(ushort)) return "ushort";
        if (t == typeof(int)) return "int";
        if (t == typeof(uint)) return "uint";
        if (t == typeof(long)) return "long";
        if (t == typeof(ulong)) return "ulong";
        if (t == typeof(float)) return "float";
        if (t == typeof(double)) return "double";
        if (t == typeof(decimal)) return "decimal";
        if (t == typeof(char)) return "char";
        return null;
    }

    /// <summary>
    /// Walks <paramref name="dottedPath"/> against <paramref name="srcType"/>, building a
    /// chained MemberExpression. Each segment must resolve to a public readable property or
    /// a public field. Errors are appended to <paramref name="errors"/> and the method returns
    /// <c>null</c> on failure.
    /// </summary>
    internal static LambdaExpression? BuildSourcePathExpression(
        Type srcType, string dottedPath, string destMemberName, Type decoratedType,
        List<ConfigurationError> errors, out Type? leafType)
    {
        leafType = null;
        var segments = dottedPath.Split('.');
        var srcParam = Expression.Parameter(srcType, "s");
        Expression current = srcParam;
        Type currentType = srcType;

        for (int i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];

            var prop = currentType.GetProperty(segment, BindingFlags.Public | BindingFlags.Instance);
            FieldInfo? field = null;
            if (prop is null)
                field = currentType.GetField(segment, BindingFlags.Public | BindingFlags.Instance);

            if (prop is null && field is null)
            {
                errors.Add(new(srcType, decoratedType, destMemberName,
                    $"[From(\"{dottedPath}\")] on '{decoratedType.Name}.{destMemberName}' — " +
                    $"segment '{segment}' not found on '{currentType.Name}'."));
                return null;
            }

            if (prop is { CanRead: false })
            {
                errors.Add(new(srcType, decoratedType, destMemberName,
                    $"[From(\"{dottedPath}\")] on '{decoratedType.Name}.{destMemberName}' — " +
                    $"segment '{segment}' on '{currentType.Name}' has no public getter."));
                return null;
            }

            if (prop is not null)
            {
                current = Expression.Property(current, prop);
                currentType = prop.PropertyType;
            }
            else
            {
                current = Expression.Field(current, field!);
                currentType = field!.FieldType;
            }
        }

        leafType = currentType;
        var funcType = typeof(Func<,>).MakeGenericType(srcType, leafType);
        return Expression.Lambda(funcType, current, srcParam);
    }

    // Test-only entry point (visible via InternalsVisibleTo to Atlas.Tests)
    internal static LambdaExpression? BuildSourcePathExpressionForTest(
        Type srcType, string dottedPath, string destMemberName, Type decoratedType,
        List<ConfigurationError> errors, out Type? leafType) =>
        BuildSourcePathExpression(srcType, dottedPath, destMemberName, decoratedType, errors, out leafType);
}
