# Atlas

A fluent, high-performance object-to-object mapper for .NET 10+.

Atlas compiles your mapping configuration once at startup into delegates and serves
every subsequent `Map<TSource, TDestination>(source)` call as a dictionary lookup
plus a delegate invocation. No reflection on the hot path.

## Requirements

- **.NET 10** or later (targets `net10.0`; uses `System.Threading.Lock`).

## Packages

Atlas ships as three packages. The core package contains the mapper itself; DI registration and LINQ projection live in separate packages.

| Feature | Package | Install |
| --- | --- | --- |
| Core mapping (`IMapper`, `Map<>()`, profiles, `[Map]` attributes) | **OGToolz.Atlas** | `dotnet add package OGToolz.Atlas` |
| DI registration (`AddAtlas(...)`) | **OGToolz.Atlas.Extensions.DependencyInjection** | `dotnet add package OGToolz.Atlas.Extensions.DependencyInjection` |
| LINQ / EF Core projection (`ProjectTo`, `UseAsDataSource`) | **OGToolz.Atlas.Projections** | `dotnet add package OGToolz.Atlas.Projections` |

> **`AddAtlas()` and `ProjectTo` are not in the core package** — install the package shown above. Each sibling package depends on `OGToolz.Atlas`, so installing one pulls in the core automatically.

## Quick start

```csharp
using Atlas;

public class OrderProfile : MapperProfile
{
    public OrderProfile()
    {
        CreateMap<OrderEntity, OrderDto>();
        CreateMap<CustomerEntity, CustomerDto>();
    }
}

var configuration = new MapperConfiguration(cfg =>
{
    cfg.AddProfile<OrderProfile>();
});
configuration.CompileMappings();           // eager — pay JIT cost at startup
configuration.AssertConfigurationIsValid(); // run once from a unit test

IMapper mapper = configuration.CreateMapper();
OrderDto dto = mapper.Map<OrderEntity, OrderDto>(entity);
```

## Dependency injection

Install **`OGToolz.Atlas.Extensions.DependencyInjection`** (separate package — see [Packages](#packages)). It adds the standard registration shape:

```csharp
using Atlas;

services.AddAtlas(typeof(Program).Assembly); // scans for MapperProfile subclasses
```

Both `MapperConfiguration` and `IMapper` are registered as singletons. Profiles
must be top-level public classes with a public parameterless constructor;
violations throw `AtlasConfigurationException` at registration time.

## Queryable projection (`Atlas.Projections`)

Install **`OGToolz.Atlas.Projections`** (separate package — see [Packages](#packages)). It translates a configured map into a LINQ expression and applies it as a `Select` over an `IQueryable`. Designed for EF Core read paths.

```csharp
using Atlas.Projections;

var dtos = db.Blogs
    .Where(b => b.Year >= 2025)
    .ProjectTo<BlogDto>(configuration)
    .ToList();
```

The configuration is validated eagerly at the call site; non-projectable constructs (delegate-form `ConvertUsing`, whether reached by convention or through a `MapFrom` binding, missing maps, unmapped destination members) throw `AtlasProjectionException` listing every problem. Default depth is 3 (per-call `maxDepth` override available). Each mapped object costs one level, whether it is a single member or an element of a collection; a nested object or a collection of mapped objects that would go deeper is projected as `null`, which is also what stops self-referencing types such as `Category.Children: List<Category>`.

See `docs/Atlas-Design-ProjectTo.md` for the full design.

## Inheritance & polymorphism

Atlas dispatches on runtime type when you declare derived maps via `Include` (on the base map) or `IncludeBase` (on the derived map):

```csharp
cfg.CreateMap<Animal, AnimalDto>()
   .Include<Dog, DogDto>()
   .Include<Cat, CatDto>();
cfg.CreateMap<Dog, DogDto>();
cfg.CreateMap<Cat, CatDto>();

Animal a = new Dog { Name = "rex", Breed = "Beagle" };
AnimalDto dto = mapper.Map<Animal, AnimalDto>(a);
// dto is actually a DogDto.
```

Polymorphic collections work transparently — `List<Animal>` containing mixed Dog/Cat instances maps element-by-element to a `List<AnimalDto>` containing DogDto/CatDto.

Member configuration on the base map flows to derived maps with the standard precedence:
1. Derived's explicit `MapFrom` / `Ignore` wins
2. Base's explicit `MapFrom` / `Ignore` is inherited
3. Convention-based match on the derived map fills the rest

`ForCtorParam` and `ForPath` bindings are inherited in the same way. Included derived maps are dispatched in a stable topological order: a pair whose source type derives from (or implements) another included pair's source type comes first, and otherwise registration order is kept. A base map's hooks reach a derived map once however many include paths lead to it. An inherited `ForPath` is skipped when the derived map has configured an explicit binding of its own on the same path, a prefix of it or a longer path under it; an inherited `ForCtorParam` is matched against the constructor the plan uses for the derived type, and otherwise applies to the derived type's writable property of the same name, without replacing an explicit property binding.

**Foot-gun**: an explicit `Ignore` on the base **overrides** convention on the derived. If you ignore `Animal.Name` on the base map, Dog will also ignore `Name` even if Dog has a matching `Name` property by convention. This is the standard semantics (consistent with AutoMapper) but commonly catches people out — keep it in mind when refactoring inheritance.

**ProjectTo limitation (v1)**: today's `Atlas.Projections` package is unaware of `Include` declarations. A `query.ProjectTo<AnimalDto>(cfg)` against a polymorphic `DbSet<Animal>` projects every row as `AnimalDto` — derived rows lose their derived shape silently. A future v3 design will lift this limitation.

See `docs/Atlas-Design-Inheritance.md` for the full design.

## Enum surface

Enum-typed properties auto-convert without an explicit `CreateMap`:

```csharp
public enum OrderStatusV1 { Pending = 1, Active = 2, Cancelled = 3 }
public enum OrderStatusV2 { Pending = 1, Active = 2, Cancelled = 3, Refunded = 4 }

public class Order { public OrderStatusV1 Status { get; set; } }
public class OrderDto { public OrderStatusV2 Status { get; set; } }

cfg.CreateMap<Order, OrderDto>();
// Status automatically maps from V1 to V2 by underlying value.
```

For customization, declare a `CreateMap<TEnumSrc, TEnumDst>()` with one or more enum methods:

```csharp
cfg.CreateMap<LegacyStatus, OrderStatusV2>()
   .MapByName(ignoreCase: true)
   .MapValue(LegacyStatus.Pending, OrderStatusV2.Active)
   .Ignore(LegacyStatus.Internal)
   .WithFallback(OrderStatusV2.Cancelled);
```

`mapper.Map<OrderStatusV2>(LegacyStatus.X)` consults: per-value override → ignore → strategy match → fallback → throws `AtlasMappingException`.

**String ↔ enum** is also auto-handled (verbatim member name, case-sensitive parse). A null string maps to `null` for a nullable enum destination. Cross-type enum mapping with different underlying types (e.g., `byte` → `int`) auto-converts.

**Strict validation:** `cfg.EnableEnumMappingValidation()` makes `AssertConfigurationIsValid()` enforce that every defined source enum value in every registered enum→enum map is covered by override / ignore / strategy / fallback.

**Foot-gun guards:**
- `Ignore(srcValue)` produces `default(TDst)`. If `default(TDst)` isn't a defined value of TDst, validation throws — use `MapValue` with an explicit dest instead.
- `[Flags]` enums: only single-bit defined values are recognized by the auto-strategy. Combinations require explicit `MapValue` declarations.
- `ProjectTo` translates a registered enum-to-enum map into a conditional expression (a SQL `CASE` on providers that support it) using the same per-value rules as in-memory mapping. A map with unresolved source values is rejected by projection validation, because a projection cannot throw per value. A source value outside the defined set projects to the map's `WithFallback` value when one is set, otherwise to the raw numeric value cast to the destination enum (a projection cannot throw). A collection of mapped enums projects element by element. With a registered `E1`→`E2` map, `E1?`→`E2?`, `E1?`→`E2` and `E1`→`E2?` follow in-memory mapping, which uses the default by-value conversion for these shapes (null gives `default`). A `MapFrom` that returns a different collection type whose elements are the same type or convertible is accepted (for example `MapFrom(s => s.Items.Select(i => i.Name))` into `List<string>`). Destination collections are built in the same shapes as in-memory mapping: arrays, anything a `List<T>` is assignable to, `ISet<T>` / `IReadOnlySet<T>` as `HashSet<T>`, and concrete types with a public constructor whose single parameter is exactly `IEnumerable<T>`; an `IEnumerable<T>` destination stays a sequence. Any other shape is rejected by projection validation with `AtlasProjectionException`.

See `docs/Atlas-Design-EnumSurface.md` for the full design.

## Reverse mapping

Declare both directions with one call. Forward conventions and source-side flattening
auto-invert; the reverse map defaults to `MemberList.None`:

```csharp
public class OrderProfile : MapperProfile
{
    public OrderProfile()
    {
        CreateMap<Order, OrderDto>()
            .ForMember(d => d.OrderTotal, opt => opt.MapFrom(s => s.Subtotal + s.Tax))
            .ReverseMap();   // returns IMappingExpression<OrderDto, Order>
    }
}
```

Forward `Customer.Name → CustomerName` flattening becomes reverse `CustomerName → Customer.Name`
unflattening — intermediates are auto-instantiated via parameterless constructors. Use `ForPath`
on either direction to override or configure nested chains explicitly:

```csharp
.ReverseMap()
.ForPath(d => d.Pricing.Total, opt => opt.MapFrom(s => s.OrderTotal))
```

**What does NOT auto-invert** (reconfigure on the returned reverse expression if needed):
- `ForMember(MapFrom(expression))` — the forward expression is not inverted.
- `Ignore()` — does not propagate to the reverse direction.
- `ConvertUsing` — custom converters generally are not invertible.
- `Include`/`IncludeBase` — inheritance chains are not reversed.
- Enum per-value overrides — the reverse pair gets default ByValue strategy with no overrides.
- Constructor parameter mappings (`ForCtorParam`).

**Foot-gun guards** (caught by `AssertConfigurationIsValid`):
- Each intermediate type in a `ForPath` or mirrored unflatten path must have a public parameterless constructor.
- Each intermediate property must have a public setter.
- Declaring both `CreateMap<D, S>()` and `CreateMap<S, D>().ReverseMap()` for the same pair throws — pick one.

> **Note:** an explicit `.ForMember(d => d.X, ...)` on the reverse map suppresses mirroring of any `X.*` flattened bindings — the user is treated as writing X wholesale. Use `.ForPath(d => d.X.Y, ...)` instead if you want to override one leaf while keeping the other mirrored bindings active.

## Before/after hooks

Run code at well-defined points around each mapping. Two flavors per direction:

```csharp
public class OrderProfile : MapperProfile
{
    public OrderProfile()
    {
        CreateMap<Order, OrderDto>()
            .BeforeMap((s, d) => s.NormalizeFields())   // inline lambda
            .AfterMap<AuditAction>();                    // DI-friendly action
    }
}

public sealed class AuditAction : IMappingAction<Order, OrderDto>
{
    private readonly ILogger<AuditAction> _log;
    public AuditAction(ILogger<AuditAction> log) => _log = log;
    public void Process(Order src, OrderDto dst) =>
        _log.LogInformation("Mapped Order {Id}", src.Id);
}
```

Multiple hooks per direction run in registration order (FIFO). With `Include`/`IncludeBase`,
base hooks fire BEFORE derived hooks for `BeforeMap`, and AFTER derived hooks for `AfterMap`
(stack-unwind order — pairs cleanly with try/finally-style intent).

Hooks fire on every `Map<>()` call (including update-in-place) and on every per-element
invocation when mapping a collection.

**DI integration.** When Atlas is registered through `AddAtlas(...)`, `IMappingAction`
implementations are instantiated via `ActivatorUtilities.CreateInstance` from the root
service provider — constructor-injecting singleton and transient services. Without DI, the
action type must have a public parameterless constructor.

**Limitation:** scoped services (HTTP context, current user, scoped EF DbContext) are NOT
supported because actions are resolved from the root provider and cached. For HTTP-context-aware
logic, inject `IHttpContextAccessor` (which is itself singleton-resolvable) and read the
per-request context inside `Process`.

**Foot-gun guards** (caught by `AssertConfigurationIsValid`):
- Action types must implement `IMappingAction<TSource, TDestination>` matching the map's pair.
- Without DI, action types require a public parameterless constructor.
- With DI, scoped-service dependencies surface as a clear error at validate time (when the SP is built with `ValidateScopes = true`).

**ProjectTo limitation.** Hooks are not translatable to IQueryable. Calling
`query.ProjectTo<TDestination>()` against a map with any hooks throws
`AtlasProjectionException` at projection-build time naming the hook count and pointing
to `Map<>()` instead.

**Hooks do NOT auto-propagate via `.ReverseMap()`** — configure hooks on the reverse
expression separately if needed.

## Value transformers

Apply post-processing functions to every value of a given destination type, registered at
three scopes — **global** on `MapperConfigurationExpression`, **profile** on `MapperProfile`,
and **type-map** on the fluent surface (`AddTransform<T>`). Composition is broad-first
(`global → profile → type-map`); within each scope, transformers run in registration order.

```csharp
public sealed class TrimAndLowerProfile : MapperProfile
{
    public TrimAndLowerProfile()
    {
        // Profile-level: applies to every map in this profile.
        ValueTransformers.Add<string>(s => s == null ? null! : s.Trim());

        CreateMap<Order, OrderDto>()
            .AddTransform<decimal>(d => Math.Round(d, 2));   // Type-map level
    }
}

var cfg = new MapperConfiguration(c =>
{
    // Global: applies to every map in the entire configuration.
    c.ValueTransformers.Add<string>(s => s == null ? null! : s.ToLowerInvariant());
    c.AddProfile<TrimAndLowerProfile>();
});
```

The API takes `Expression<Func<T, T>>` so the same registration works for both:

- **In-memory** `mapper.Map<TDestination>(source)` — the expression is compiled to a delegate.
- **`query.ProjectTo<TDestination>(cfg)`** — the expression is inlined into the LINQ
  projection. EF Core (and other LINQ providers) translate translatable lambdas to SQL
  natively (e.g., `s => s.Trim()` → `LTRIM(RTRIM(...))`).

**Type matching is exact.** `Add<string>` matches `string` destinations only — not `object`,
not other assignable types. `Add<int>` matches `int` only — register `Add<int?>` separately
for nullable destinations.

**Hooks vs transformers.** Hooks (`BeforeMap` / `AfterMap`) fire around the WHOLE map; value
transformers fire on each property assignment of the matching type. The two compose
independently.

**ProjectTo limitations.** A transformer using constructs the LINQ provider can't translate
(custom static method calls, captures of mutable state, etc.) will fail at query-execution
time with the provider's standard "expression cannot be translated" error. Atlas does not
pre-inspect lambdas.

**Transformers do NOT auto-propagate** via `.ReverseMap()` or `Include`/`IncludeBase` — each
direction or derived map declares its own type-map-level transformers, or relies on
profile/global scope.

## Conditional mapping

Two per-member predicates that gate property mapping at runtime. `PreCondition(s => predicate)`
runs **before** source-side resolution — use it when the resolution is expensive and would be
wasted work if the predicate fails. `Condition((s, value) => predicate)` runs **after**
resolution — use it when the predicate depends on the resolved value.

Pipeline order: **PreCondition → resolve → Condition → assign**.

```csharp
CreateMap<Order, OrderDto>()
    .ForMember(d => d.Total, opt =>
    {
        opt.PreCondition(s => s.Items != null && s.Items.Count > 0);
        opt.MapFrom(s => s.Items.Sum(i => i.Price * i.Quantity));
        opt.Condition((s, total) => total > 0);
    });
```

Skip semantics:

- **Fresh `Map<TDest>(src)`**: skipped property is `default(TMember)`.
- **Update-in-place `Map<TS,TD>(src, existingDest)`**: skipped property preserves the
  existing destination value.
- **`ProjectTo<TDest>(query)`**: skipped property is `default(TMember)` (a projection
  materializes a fresh row).

Both predicates are `Expression<Func<...>>` and translate to SQL `CASE WHEN` in `ProjectTo`.
Untranslatable predicates fail at query-execution time with the LINQ provider's standard error.

Predicates flow base→derived through inheritance via the existing explicit-config precedence
rule. Predicates do NOT auto-flip across `.ReverseMap()` — reconfigure on the reverse
expression.

## Null substitution

`NullSubstitute` supplies a fallback value when the resolved source member is null.
The substitute is source-typed and runs through the same conversion pipeline as a
real source value.

```csharp
CreateMap<CustomerEntity, CustomerDto>()
    .ForMember(d => d.Name, opt => opt.NullSubstitute("Unknown"))
    .ForMember(d => d.Score, opt => opt.NullSubstitute(0))
    .ForMember(d => d.GeneratedId, opt => opt.NullSubstitute(() => Guid.NewGuid()));
```

Pipeline placement: **PreCondition → resolve → null-substitute → convert → transform →
Condition → assign**. Value transformers and `Condition` see the substituted (non-null)
value, never the original null.

Validator rules:
- **Unreachable substitute** on a non-nullable value-typed source member errors at
  `AssertConfigurationIsValid()`.
- **Type-mismatch** when the substitute's type isn't assignable to the source-member type errors.

Translates to SQL `COALESCE` in `ProjectTo<>()`. Substitutes flow base→derived through
inheritance via the existing explicit-config precedence rule. Substitutes do NOT
auto-flip across `.ReverseMap()`.

## Open generics

A single `CreateMap(typeof(Source<>), typeof(Destination<>))` registration applies to
every closed instantiation at runtime. Atlas materializes a closed `TypeMap` per closed
pair on first use via `MapperRegistry.GetTypeMap`'s lazy fallback, then caches it.

```csharp
public class Wrapper<T> { public T Value { get; set; } }
public class WrapperDto<T> { public T Value { get; set; } }

var cfg = new MapperConfiguration(c =>
{
    c.CreateMap(typeof(Wrapper<>), typeof(WrapperDto<>));
});
var mapper = cfg.CreateMapper();

var intDto = mapper.Map<WrapperDto<int>>(new Wrapper<int> { Value = 42 });
var stringDto = mapper.Map<WrapperDto<string>>(new Wrapper<string> { Value = "hi" });
```

**Closed-pair-takes-precedence rule:** when a user has registered both the open
template AND a specific closed pair, the closed pair wins. This is the documented
escape hatch for per-member overrides on a specific instantiation.

**Convention-only:** open-generic registrations carry no fluent surface — no
`ForMember`, no `Include`, no `BeforeMap`, no `NullSubstitute`, no `ReverseMap`.
Users who need any of these register the specific closed pair via the generic
`CreateMap<TSrc, TDst>()` overload.

**Validation:** open-generic templates are excluded from `AssertConfigurationIsValid()`
per the "not every closed combination is valid" rule. Materialized closed pairs that
exist by validation time will be validated as a side effect of being in the closed-pair
registry.

**Translates to ProjectTo:** `query.ProjectTo<WrapperDto<int>>(cfg)` triggers
materialization on first call and reuses the cached closed `TypeMap` for subsequent
projections.

## Dynamic / dictionary mapping

Atlas maps between strongly-typed POCOs and three recognized dynamic shapes
without any registration:

- `IDictionary<string, object>`
- `ExpandoObject`
- `Dictionary<string, object>`

Use cases: JSON documents, MongoDB BSON, configuration-shaped inputs.

```csharp
// Reading: dict → POCO
var dict = new Dictionary<string, object>
{
    ["OrderId"] = 42L,                              // long → int
    ["CustomerName"] = "Alice",
    ["Customer.Email"] = "alice@example.com",       // dot-notation populates nested
    ["Lines"] = new[] { new Dictionary<string, object> { ["Sku"] = "X" } }
};
var order = mapper.Map<OrderDto>(dict);             // no CreateMap needed

// Writing: POCO → dict (any of the three shapes)
ExpandoObject e = mapper.Map<ExpandoObject>(order);
Dictionary<string, object> d = mapper.Map<Dictionary<string, object>>(order);

// dynamic-friendly output
dynamic json = mapper.Map<ExpandoObject>(order);
var name = json.CustomerName;
```

Behavior summary:

- Convention-only — no `CreateMap` registration.
- Honors the configuration's case-sensitivity setting for both top-level key match and dot-notation prefix scan.
- Missing keys leave the destination at `default(T)` for fresh `Map`; preserve existing for update-in-place `Map(src, existing)`.
- Excess dict keys silently ignored.
- Nested POCOs read from nested-dict values OR from dot-notation keys (`"Customer.Email"`); top-level wins.
- Nested POCOs emit as nested `ExpandoObject` regardless of outer destination shape.
- Enums emit as their underlying number. Reading an integral value into an enum member works like a C# cast; enum names parse case-insensitively.
- Dict → POCO writes only properties with a public setter; POCO → dict reads only properties with a public getter.
- Nullable value-type properties convert (a null value stays null).
- All conversions and parsing use the invariant culture. Values of user-defined `IConvertible` types, and `DBNull`, convert to `string` (and to the other primitive targets) through `Convert.ChangeType` with the invariant culture.
- POCO → dict decides by the value's runtime type: primitives, `string`, `decimal`, `Guid`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan` and similar scalar types are stored as they are.
- A string value is treated as a collection only when the element type is `char`; otherwise `AtlasMappingException` is thrown.
- Errors raised by a nested map reach the caller with their original exception type.
- `Atlas.Projections` rejects dynamic-shape mappings (LINQ providers can't translate
  arbitrary key lookups).
- Self-pair round-trips (`ExpandoObject → ExpandoObject`, `Dictionary<string, object> → Dictionary<string, object>`, etc.) are not supported by the convention-only path; explicit `CreateMap` registration of dynamic-shape pairs is a known v1 limitation (see `docs/Atlas-Design-DynamicMapping.md` §7.5). For dict-to-dict copy semantics, iterate manually.
- Profile-scoped value transformers do NOT fire on dynamic TypeMaps; only global-scope transformers compose.

See `docs/Atlas-Design-DynamicMapping.md` for the full specification.

## Attribute-based configuration

Decorate destination classes with `[Map(typeof(SourceType))]` to declare mappings without writing a profile. Attributes coexist with profiles; both are discovered by `cfg.AddMaps(asm)` and `services.AddAtlas(asm)`.

```csharp
[Map(typeof(Order))]
public class OrderDto
{
    public int Id { get; init; }

    [From("Customer.Name")]
    public string CustomerName { get; init; } = "";

    [Skip]
    public decimal Total { get; init; }

    [DefaultWhenNull("(no email)")]
    public string Email { get; init; } = "";
}

services.AddAtlas(typeof(OrderDto).Assembly);
// Discovers OrderDto via [Map]; mapping is convention + member-attribute driven.
```

### What attributes can express

| Feature | Attribute |
| --- | --- |
| Class declaration | `[Map(typeof(SourceType))]` |
| Validation policy | `[Map(MemberList = MemberList.Source)]` |
| Auto-reverse | `[Map(ReverseMap = true)]` |
| Cycle-safe (PreserveReferences) | `[Map(PreserveReferences = true)]` |
| Skip member | `[Skip]` |
| Source-member redirect | `[From("Customer.Name")]` (incl. dotted paths) |
| Null fallback | `[DefaultWhenNull("default")]` |

### What attributes can't express

Attributes can't carry lambdas. Use a fluent profile (or a fluent `cfg.CreateMap<>` call) for: `MapFrom(expr)`, `Condition` / `PreCondition`, `BeforeMap` / `AfterMap` lambdas or typed actions, `ConvertUsing`, `AddTransform`, `Include` / `IncludeBase`, `ForCtorParam`, `ForPath`, factory-form `NullSubstitute`, per-value enum overrides.

### Discovery rule

A `[Map]`-decorated type must be **public** — either top-level or nested inside public type(s). Non-public (`internal`/`private`) decorated types raise a clear `AtlasConfigurationException` at scan time rather than being silently skipped. Public nested types (e.g. a DTO nested in a public host class) are discovered and mapped.

### Conflict rule

A `(TSource, TDestination)` pair must be declared exactly once. Declaring the same pair via both an attribute and a fluent `CreateMap` throws at config-build naming both registration sites. The same rule applies to two fluent `CreateMap` calls for the same pair (behavior change in v2 — see Migration notes below).

### Profile-scope value transformer note

Profile-scope value transformers do NOT fire on attribute-declared TypeMaps (they have no originating profile). Use global-scope transformers (`cfg.ValueTransformers.Add<T>(...)`) for cross-cutting transforms, or fluent profile-declared maps for profile-scoped ones.

### Migration notes

#### v1 → v2 with #12: duplicate `CreateMap` is now an error

Previous v1 behavior on duplicate non-reverse `CreateMap` calls was silent last-write-wins. With #12 shipped, any second registration for the same `(TSource, TDestination)` pair throws `AtlasConfigurationException` at config-build, regardless of registration origin (profile fluent, scanner-translated attribute, repeated `cfg.CreateMap` on the configuration root, `.ReverseMap()`).

Suggested migration: run existing tests against the new version. If any throw `AtlasConfigurationException` mentioning duplicate registration, the test exposed a latent configuration bug — pick one of the two registration sites and remove the other. The error message names both registration origins so the offending duplicate is easy to find.

Note: this also makes calling `cfg.AddMaps(asm)` twice with the same assembly (which was previously idempotent in v1) a duplicate-registration error in v2. Call `AddMaps` exactly once per assembly per configuration.

## Expression translation (UseAsDataSource)

Wrap an `IQueryable<TSource>` and write filtering, sorting, and paging in destination-DTO terms. Atlas translates the destination-typed lambdas back to source-typed expressions before they hit your LINQ provider.

```csharp
public class OrderProfile : MapperProfile
{
    public OrderProfile() { CreateMap<Order, OrderDto>(); }
}

// In a controller:
var orders = db.Orders
    .UseAsDataSource(mapperConfig)
    .For<OrderDto>()
    .Where(d => d.CustomerName.StartsWith("A"))
    .OrderBy(d => d.Total)
    .Take(10)
    .ToList();
```

The wrapper translates `d.CustomerName.StartsWith("A")` to `src.Customer.Name.StartsWith("A")` (per the typemap's `SourcePath`) before applying it to the underlying `IQueryable<Order>`. EF Core sees a normal source-typed expression and emits SQL like:

```sql
SELECT TOP(10) [proj].[Id], [c].[FirstName] AS [CustomerFirstName], ...
FROM [Orders] AS [proj]
INNER JOIN [Customers] AS [c] ON [proj].[CustomerId] = [c].[Id]
WHERE [c].[FirstName] LIKE 'A%'
ORDER BY [proj].[Total]
```

When a destination member's type differs from the source member's (for example `int` to `long`, or `int?` to `int`), the source value is converted, so `Where`, `OrderBy` and `Count` work against it. A chain that continues into a member of such a scalar (`d => d.Name.Length`) is translated as well.

### Operator scope

| Category | Operators |
| --- | --- |
| Filtering | `Where` |
| Ordering | `OrderBy`, `OrderByDescending`, `ThenBy`, `ThenByDescending` |
| Paging | `Skip`, `Take` |
| Terminal predicate | `Any`, `All`, `Count(predicate)`, `First[OrDefault](predicate)`, `Single[OrDefault](predicate)`, `Last[OrDefault](predicate)` |

`Select`, `SelectMany`, `GroupBy`, `Include`, `Join`, async LINQ (`ToListAsync` etc.) are not on the wrapper. Use `AsQueryable()` to drop down to a translated `IQueryable<TDestination>`:

```csharp
var totals = db.Orders.UseAsDataSource(mapperConfig).For<OrderDto>()
    .Where(d => d.Total > 0)
    .AsQueryable()                  // returns IQueryable<OrderDto> with ProjectTo applied
    .Select(d => d.Total)            // standard LINQ from here
    .ToListAsync();
```

### Direct-use helper

`cfg.Translate<TSource, TDestination, TResult>(destExpr)` returns a translated `Expression<Func<TSource, TResult>>` for power-user composition:

```csharp
var srcPredicate = mapperConfig.Translate<Order, OrderDto, bool>(d => d.CustomerName == "Alice");
// srcPredicate is now Expression<Func<Order, bool>>: src => src.Customer.Name == "Alice"

var orders = db.Orders.Where(srcPredicate).ProjectTo<OrderDto>(mapperConfig).ToList();
```

### Rejection rule

Predicates against destination members that have no source mapping throw `AtlasProjectionException` at the operator call site:

- `[Skip]`'d members → "destination member 'OrderDto.X' is configured with Ignore() and cannot be referenced in a UseAsDataSource expression."
- Constant-mapped members (`MapFrom("active")`) → "destination member 'OrderDto.Status' is a constant; predicates against it are trivially true/false."
- Unmapped members (no convention or fluent source) → "destination member 'OrderDto.X' has no PropertyMap."

The error message names the destination member so you can fix the configuration without reading the stack trace.

**Note on rejection point:** if the underlying TypeMap rejects projection (hooks, `PreserveReferences`, dynamic-shape, or `ForPath`), the rejection error message depends on whether you call any translated operator first:
- `wrapper.Where(d => d.X).ToList()` — Phase 2 dual-gate fires inside the translator at `.Where(...)` time. Error has the `"UseAsDataSource translation: "` prefix.
- `wrapper.ToList()` (no operator) — routes through `ProjectTo` directly. Error is the standard `ProjectTo` rejection message without the prefix.

Both throw `AtlasProjectionException` with the same diagnostic content; only the wrapping prefix differs.

### Caching

Translation results cache per `(TypePair, lambda-reference-identity)`. The cache holds each entry weakly against its lambda, so an entry is released when the lambda is collected. Reuse `static readonly Expression<>` lambdas to maximize cache hits:

```csharp
public static class OrderFilters
{
    public static readonly Expression<Func<OrderDto, bool>> Active = d => d.Status == "Active";
}

// Both calls hit the cache after the first one:
db.Orders.UseAsDataSource(cfg).For<OrderDto>().Where(OrderFilters.Active).ToList();
db.Orders.UseAsDataSource(cfg).For<OrderDto>().Where(OrderFilters.Active).ToList();
```

Freshly-constructed lambdas (`d => d.Total > 100`) miss the cache (different reference each call). They translate once each and are released with the lambda; correctness unchanged.

### Limitations

- **Inner lambdas on collection-typed destination members are not translated** in v1. `d => d.Lines.Any(l => l.Total > 100)` throws at translate time; rewrite the predicate against the source (`db.Orders.Where(o => o.Lines.Any(l => l.Total > 100)).UseAsDataSource(cfg).For<OrderDto>()`) or use `AsQueryable()` and operate on the materialized destination collection.
- **Property access on collection-typed destination members is not specialized** in v1. `d => d.Lines.Count` (the property accessor on `IList<>`/`ICollection<>`/`IEnumerable<>`) is rejected with a "nested map not registered" error rather than translated to `src.Lines.Count`. Workaround: rewrite against the source (`db.Orders.Where(o => o.Lines.Count > 0).UseAsDataSource(cfg).For<OrderDto>()`).
- **Derived-type dispatch via inheritance is not supported.** A wrapper bound to a base typemap can't translate predicates against derived-only properties. Workaround: `query.OfType<OnlineOrder>().UseAsDataSource(cfg).For<OnlineOrderDto>()`.
- **Bare-parameter usage** (`d => d == other` or `d => SomeFn(d)`) is not pre-detected. The LINQ provider's standard error fires at query execution.

### Compatibility with v2 features

| Feature | UseAsDataSource v1 |
| --- | --- |
| ProjectTo (#1) | ✓ Composes via enumeration |
| Inheritance (#2) | ✓ Root only; derived-dispatch limited |
| Enum surface (#3) | ✓ Works |
| ReverseMap (#4) | ✓ Works |
| `ForPath` (#4) | ✗ Rejected by existing dual-gate |
| Hooks (#5) | ✗ Rejected by existing dual-gate |
| Value transformers (#6 global/typemap) | ✓ Works |
| Profile-scope transformers (#6) | ✗ Don't fire (`OriginatingProfile == null`) |
| Conditional mapping (#7) | ✓ Inlined |
| Null substitution (#8) | ✓ Translates to `COALESCE` (projection only — predicate path is a v1 limitation) |
| Open generics (#9) | ✓ Closed pair via lazy materialization |
| Dynamic mapping (#10) | ✗ Rejected by existing dual-gate |
| `PreserveReferences` (#11) | ✗ Rejected by existing dual-gate |
| Attribute config (#12) | ✓ Works |

## Reference handling for cycles

Atlas can map graphs with cycles or shared references safely, opt-in per typemap.
Without this opt-in, mapping a cyclic graph stack-overflows — by design, since
cycle detection has runtime cost.

```csharp
class Person
{
    public string Name { get; set; }
    public Person Boss { get; set; }            // self-cycle: alice.Boss = alice
}

cfg.CreateMap<Person, PersonDto>().PreserveReferences();

var alice = new Person { Name = "Alice" };
alice.Boss = alice;                              // cycle
var dto = mapper.Map<PersonDto>(alice);          // works — no stack overflow
// dto.Boss == dto (same instance; identity preserved)
```

Behavior summary:

- Convention: ONE flag on the OUTERMOST typemap of a potentially-cyclic graph
  is enough. Inner typemaps inherit cycle-safety at runtime via a per-call
  cache threaded through the call chain.
- A top-level collection or dictionary whose elements use a flagged map gets a
  reference-tracking context, and so does an unflagged base map with a flagged
  included derived map.
- Once a call has a reference-tracking context, every map in that call uses it, flagged or not:
  with a top-level collection that reaches a flagged map, a repeated unflagged element maps to
  one shared instance. For a reference-type source, a value-type (struct) destination also uses
  the cache as a cycle guard: a re-entrant map of a source that is already being mapped returns
  the struct registered at the start (default or constructor-created, not yet populated), so a
  cyclic graph terminates; the finished struct is registered again once populated, so a source
  instance mapped a second time gets a fully populated copy.
- Pre-population semantics: a destination is registered into the cache BEFORE
  its members are populated, which is what breaks cycles. Back-references
  resolve to the partially-constructed destination, fully populated by the
  time control returns to the caller.
- Shared references are also preserved: a `Department` referenced by 5
  `Employee` instances produces ONE `DepartmentDto` shared across all 5
  destination back-references.
- Hooks (`BeforeMap`/`AfterMap`), value transformers, conditional predicates,
  and null substitutes fire on the FIRST allocation only — cache hits skip
  the body entirely (no double-invocation of side effects).
- Propagates through `.ReverseMap()`, `Include<>` inheritance, and open-generic
  template materializations.
- `Atlas.Projections` rejects PreserveReferences typemaps — LINQ providers
  cannot model identity tracking. Use `mapper.Map<>()` for cycle-safe in-memory
  mapping; use `ProjectTo` only for non-cyclic projections.

Limitations (v1):

- Cannot be combined with `ConvertUsing<TConverter>()` — the converter replaces
  the body that the cache would wrap. Validator rejects the combination at
  `AssertConfigurationIsValid()` time.
- The cycle-safety flag must be on the OUTERMOST typemap of a potentially-cyclic
  graph. Marking only an INNER typemap (e.g., Employee → EmployeeDto) without
  marking its OUTER caller (e.g., Department → DepartmentDto) means the inner
  cycle protection is unreachable from the outer call. v3 may relax this.
- No custom reference-handler interface in v1 — built-in handler only.
- No per-call opt-in (`mapper.Map(src, opts => ...)`) in v1 — per-typemap only.
- Hooks and transformers cannot inspect the cycle-cache directly; they see
  destinations they create. Cyclically-referenced destinations may appear
  partially-populated to a hook fired during their own allocation phase
  (a known and documented limitation).

See `docs/Atlas-Design-ReferenceHandling.md` for the full specification.

## What's in v1

| Feature | Notes |
|---|---|
| Convention-based name matching | PascalCase canonical form; `CaseSensitive` toggle. A `MapperProfile` may set its own naming conventions and `CaseSensitive`; they apply to that profile's maps, and the configuration-level value applies where the profile sets none. `T?` source members bind to `T` destination members of the same name; null gives `default(T)`. |
| Naming-convention translation | PascalCase ↔ camelCase ↔ snake_case. |
| Recursive flattening | `Customer.Name` → `CustomerName`; intermediate members with multi-word names resolve too (`BillingAddressCity` → `BillingAddress.City`). An exact same-name member wins. |
| `ForMember` / `Ignore` | Per-destination-member overrides. A nested selector (`d => d.Inner.Name`) throws `ArgumentException` at configuration time; use `ForPath`. A selector whose receiver is the parameter behind a cast or interface conversion is accepted. |
| `MapFrom(expression)` / `MapFrom(constant)` | Source override or literal value. |
| Constructor / record / `init` / `required` mapping | Constructor parameters always match case-insensitively. |
| `ConvertUsing<T>()` and lambda converters | Whole-type custom conversion. |
| Runtime-typed source | `mapper.Map<TDestination>(object source)` resolves by the runtime type of the source: an exact map first, then base types nearest first, then the most specific registered interface. The result is cached per runtime type. |
| Collections | `T[]`, `List<T>` and the interfaces it implements (`IList<T>`, `ICollection<T>`, `IEnumerable<T>`, `IReadOnlyList<T>`, …), `ISet<T>` and `IReadOnlySet<T>` (built as `HashSet<T>`), and concrete collection types with a public constructor whose single parameter is exactly `IEnumerable<T>` (for example `HashSet<T>`); elements are passed in source enumeration order, so the final order is whatever that constructor produces (a `Stack<T>` built from a `Stack<T>` comes out reversed). The element map is not resolved until a non-null element needs it, so an empty or all-null collection maps even with no element map registered. Any other destination collection type throws `AtlasMappingException`. Top-level `mapper.Map<List<TDst>>(srcList)` auto-maps element-by-element when the element map `TSrc → TDst` is registered — no explicit collection `CreateMap` needed. |
| `Dictionary<K,V>` | Element-by-element mapping. |
| Update-in-place | `mapper.Map(source, existingDestination)`. Dispatches to an included derived map when the runtime source type matches and the destination instance is of the derived destination type. A map configured with `ConvertUsing<TConverter>()` passes the existing destination to `ITypeConverter.Convert(source, destination)` (the converter must write into it; its return value is ignored); a delegate-form `ConvertUsing(Func<,>)` map throws `AtlasMappingException`, because the converter's result cannot reach the caller. |
| Validation | `AssertConfigurationIsValid()` returns every error in one exception. It checks `MapFrom` result types, constructor parameters of classes built through a constructor, and collection members (an unbuildable destination collection type, or element types with no registered map). With `MemberList.Source`, source members read inside `MapFrom` expressions count as mapped. |
| Eager compile | `CompileMappings()` removes first-call latency. |
| Lazy compile | First call to a registered map compiles it under a lock; lookups of already compiled maps are lock-free. |
| Assembly scanning | `services.AddAtlas(...)` overloads, marker generic, params Assembly[]. |

## Deferred to v2

All thirteen Atlas v2 deferred features have shipped. See individual sections above and `docs/` for full design documents.

## Performance

`tests/Atlas.Benchmarks` ships three BenchmarkDotNet classes:

- `WarmCallBenchmarks` — flat POCO, 3-level nested, list-of-100. Allocation column is the
  load-bearing metric; warm-call mapping should allocate exactly the destination plus
  collection structures (no internal context bags).
- `ConfigBuildBenchmarks` — configuration build + compile latency.
- `ColdCallBenchmarks` — combined build + first-call cost.

Run with `dotnet run -c Release --project tests/Atlas.Benchmarks -- --filter '*'`.

## Coverage

Run with coverage:

```
dotnet test tests/Atlas.Tests/Atlas.Tests.csproj --collect:"XPlat Code Coverage"
reportgenerator -reports:tests/Atlas.Tests/TestResults/**/coverage.cobertura.xml -targetdir:coverage -reporttypes:TextSummary
```

| Project | Line | Branch (target) | Status |
|---|---|---|---|
| `Atlas` | 94.6% | 83.5% | Met. |
| `Atlas.Extensions.DependencyInjection` | 94.7% | 100% | Met. |
| `Atlas.Projections` | 93.9% | 84.8% | Met. |

## License

See `LICENSE`.
