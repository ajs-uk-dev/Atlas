using System.Collections.Generic;
using System.Dynamic;
using System.Globalization;
using Atlas;

namespace Atlas.Tests;

public class MapperDynamicMappingFixTests
{
    private static readonly CultureInfo NonInvariantCulture = new("de-DE");

    private static IMapper CreateMapper() => new MapperConfiguration(_ => { }).CreateMapper();

    private static T WithCulture<T>(CultureInfo culture, Func<T> action)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try { return action(); }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    public enum DmfStatus { None = 0, Active = 1, Closed = 2 }

    public enum DmfByteStatus : byte { Off = 0, On = 1 }

    public class DmfAccessors
    {
        public string? Name { get; set; }
        public bool PrivateSet { get; private set; }
        public bool ProtectedSet { get; protected set; }
        public bool InternalSet { get; internal set; }
        public string? InitOnly { get; init; }
        public int PrivateGet { private get; set; }
        public int ReadOnly { get; } = 7;
        public int ReadPrivateGetValue() => PrivateGet;
    }

    public record DmfRecordWithPrivateSetter(int Id)
    {
        public bool Hidden { get; private set; }
    }

    public class DmfNullables
    {
        public int? Age { get; set; }
        public Guid? Id { get; set; }
        public DmfStatus? Status { get; set; }
        public DateTime? When { get; set; }
        public DateOnly? Day { get; set; }
    }

    public class DmfEnums
    {
        public DmfStatus Status { get; set; }
        public DmfByteStatus Switch { get; set; }
    }

    public class DmfCultureTarget
    {
        public double Ratio { get; set; }
        public decimal Amount { get; set; }
        public string? Text { get; set; }
        public DateTime When { get; set; }
        public TimeSpan Span { get; set; }
        public int Count { get; set; }
    }

    public class DmfScalars
    {
        public object? Payload { get; set; }
        public DateOnly Day { get; set; }
        public TimeOnly Time { get; set; }
        public TimeSpan Span { get; set; }
        public DateTimeOffset Stamp { get; set; }
        public Guid Id { get; set; }
        public decimal Amount { get; set; }
        public DateOnly? OptionalDay { get; set; }
        public Half Ratio { get; set; }
    }

    public class DmfInner
    {
        public string? Label { get; set; }
        public int Number { get; set; }
    }

    public class DmfHolder
    {
        public object? Payload { get; set; }
    }

    public class DmfTags
    {
        public List<string>? Tags { get; set; }
        public List<char>? Chars { get; set; }
        public char[]? CharArray { get; set; }
        public int[]? Numbers { get; set; }
    }

    public class DmfChild
    {
        public int Age { get; set; }
    }

    public class DmfParent
    {
        public List<DmfChild>? Kids { get; set; }
        public DmfChild? Single { get; set; }
    }

    public class DmfThrowingInner
    {
        public int Boom => throw new InvalidOperationException("getter failed");
    }

    public class DmfThrowingOuter
    {
        public DmfThrowingInner? Inner { get; set; }
    }

    public sealed class DmfCounted
    {
        public string Text { get; init; } = "";
    }

    public class DmfName
    {
        public string? Name { get; set; }
    }

    [Fact]
    public void DictToPoco_PrivateSetter_IsNotWritten()
    {
        var dict = new Dictionary<string, object> { ["PrivateSet"] = true, ["ProtectedSet"] = true, ["InternalSet"] = true };

        var poco = CreateMapper().Map<DmfAccessors>(dict);

        Assert.False(poco.PrivateSet);
        Assert.False(poco.ProtectedSet);
        Assert.False(poco.InternalSet);
    }

    [Fact]
    public void DictToPoco_PublicAndInitOnlySetters_AreWritten()
    {
        var dict = new Dictionary<string, object> { ["Name"] = "alice", ["InitOnly"] = "init" };

        var poco = CreateMapper().Map<DmfAccessors>(dict);

        Assert.Equal("alice", poco.Name);
        Assert.Equal("init", poco.InitOnly);
    }

    [Fact]
    public void DictToPoco_PrivateSetterOnConstructorMappedType_IsNotWritten()
    {
        var dict = new Dictionary<string, object> { ["Id"] = 3, ["Hidden"] = true };

        var poco = CreateMapper().Map<DmfRecordWithPrivateSetter>(dict);

        Assert.Equal(3, poco.Id);
        Assert.False(poco.Hidden);
    }

    [Fact]
    public void DictToPocoUpdate_PrivateSetter_IsNotWritten()
    {
        var existing = new DmfAccessors();
        var dict = new Dictionary<string, object> { ["PrivateSet"] = true, ["Name"] = "bob" };

        CreateMapper().Map(dict, existing);

        Assert.False(existing.PrivateSet);
        Assert.Equal("bob", existing.Name);
    }

    [Fact]
    public void PocoToDict_PrivateGetter_IsNotRead()
    {
        var dict = CreateMapper().Map<Dictionary<string, object>>(new DmfAccessors { Name = "alice", PrivateGet = 5 });

        Assert.False(dict.ContainsKey("PrivateGet"));
        Assert.Equal("alice", dict["Name"]);
        Assert.Equal(7, dict["ReadOnly"]);
    }

    [Fact]
    public void DictToPoco_LongToNullableInt_Converts()
    {
        var poco = CreateMapper().Map<DmfNullables>(new Dictionary<string, object> { ["Age"] = 5L });

        Assert.Equal(5, poco.Age);
    }

    [Fact]
    public void DictToPoco_StringToNullableGuid_Converts()
    {
        var id = Guid.NewGuid();

        var poco = CreateMapper().Map<DmfNullables>(new Dictionary<string, object> { ["Id"] = id.ToString() });

        Assert.Equal(id, poco.Id);
    }

    [Fact]
    public void DictToPoco_StringToNullableDateTime_Converts()
    {
        var poco = CreateMapper().Map<DmfNullables>(new Dictionary<string, object> { ["When"] = "2026-05-06" });

        Assert.Equal(new DateTime(2026, 5, 6), poco.When);
    }

    [Fact]
    public void DictToPoco_NullForNullableProperty_StaysNull()
    {
        var poco = CreateMapper().Map<DmfNullables>(new Dictionary<string, object> { ["Age"] = null!, ["Id"] = null! });

        Assert.Null(poco.Age);
        Assert.Null(poco.Id);
    }

    [Fact]
    public void DictToPoco_NullableValueAlreadyOfTargetType_IsAssigned()
    {
        var poco = CreateMapper().Map<DmfNullables>(new Dictionary<string, object> { ["Age"] = 9 });

        Assert.Equal(9, poco.Age);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(2L)]
    [InlineData((short)2)]
    [InlineData((byte)2)]
    [InlineData(2u)]
    [InlineData(2UL)]
    public void DictToPoco_IntegralToEnum_Converts(object value)
    {
        var poco = CreateMapper().Map<DmfEnums>(new Dictionary<string, object> { ["Status"] = value });

        Assert.Equal(DmfStatus.Closed, poco.Status);
    }

    [Fact]
    public void DictToPoco_IntegralToEnum_DoesNotRequireDefinedValue()
    {
        var poco = CreateMapper().Map<DmfEnums>(new Dictionary<string, object> { ["Status"] = 99 });

        Assert.Equal((DmfStatus)99, poco.Status);
    }

    [Fact]
    public void DictToPoco_IntegralToEnum_TruncatesLikeCast()
    {
        const long outOfRange = (1L << 32) + 2;

        var poco = CreateMapper().Map<DmfEnums>(new Dictionary<string, object> { ["Status"] = outOfRange });

        Assert.Equal((DmfStatus)unchecked((int)outOfRange), poco.Status);
    }

    [Fact]
    public void DictToPoco_IntegralToByteBackedEnum_Converts()
    {
        var poco = CreateMapper().Map<DmfEnums>(new Dictionary<string, object> { ["Switch"] = 1 });

        Assert.Equal(DmfByteStatus.On, poco.Switch);
    }

    [Fact]
    public void DictToPoco_IntegralToNullableEnum_Converts()
    {
        var poco = CreateMapper().Map<DmfNullables>(new Dictionary<string, object> { ["Status"] = 1L });

        Assert.Equal(DmfStatus.Active, poco.Status);
    }

    [Fact]
    public void DictToPoco_EnumName_StillParsesIgnoringCase()
    {
        var poco = CreateMapper().Map<DmfEnums>(new Dictionary<string, object> { ["Status"] = "closed" });

        Assert.Equal(DmfStatus.Closed, poco.Status);
    }

    [Fact]
    public void DictToPoco_UnknownEnumName_ThrowsAtlasMappingException()
    {
        var dict = new Dictionary<string, object> { ["Status"] = "nope" };

        Assert.Throws<AtlasMappingException>(() => CreateMapper().Map<DmfEnums>(dict));
    }

    [Fact]
    public void PocoToDictToPoco_Enums_RoundTrip()
    {
        var mapper = CreateMapper();
        var source = new DmfEnums { Status = DmfStatus.Closed, Switch = DmfByteStatus.On };

        var dict = mapper.Map<Dictionary<string, object>>(source);
        var back = mapper.Map<DmfEnums>(dict);

        Assert.Equal(DmfStatus.Closed, back.Status);
        Assert.Equal(DmfByteStatus.On, back.Switch);
    }

    [Fact]
    public void DictToPoco_StringToDouble_UsesInvariantCulture()
    {
        var poco = WithCulture(NonInvariantCulture, () =>
            CreateMapper().Map<DmfCultureTarget>(new Dictionary<string, object> { ["Ratio"] = "1.5" }));

        Assert.Equal(1.5, poco.Ratio);
    }

    [Fact]
    public void DictToPoco_StringToDecimal_UsesInvariantCulture()
    {
        var poco = WithCulture(NonInvariantCulture, () =>
            CreateMapper().Map<DmfCultureTarget>(new Dictionary<string, object> { ["Amount"] = "2.25" }));

        Assert.Equal(2.25m, poco.Amount);
    }

    [Fact]
    public void DictToPoco_DoubleToString_UsesInvariantCulture()
    {
        var poco = WithCulture(NonInvariantCulture, () =>
            CreateMapper().Map<DmfCultureTarget>(new Dictionary<string, object> { ["Text"] = 1.5 }));

        Assert.Equal("1.5", poco.Text);
    }

    [Fact]
    public void DictToPoco_StringToDateTime_UsesInvariantCulture()
    {
        var poco = WithCulture(NonInvariantCulture, () =>
            CreateMapper().Map<DmfCultureTarget>(new Dictionary<string, object> { ["When"] = "01/02/2026" }));

        Assert.Equal(new DateTime(2026, 1, 2), poco.When);
    }

    [Fact]
    public void DictToPoco_StringToTimeSpan_UsesInvariantCulture()
    {
        var poco = WithCulture(NonInvariantCulture, () =>
            CreateMapper().Map<DmfCultureTarget>(new Dictionary<string, object> { ["Span"] = "00:00:01.5" }));

        Assert.Equal(TimeSpan.FromMilliseconds(1500), poco.Span);
    }

    [Fact]
    public void DictToPoco_UnparsableString_ThrowsAtlasMappingException()
    {
        var dict = new Dictionary<string, object> { ["Count"] = "abc" };

        var ex = Assert.Throws<AtlasMappingException>(() => CreateMapper().Map<DmfCultureTarget>(dict));

        Assert.Contains("'Count'", ex.Message);
    }

    [Fact]
    public void DictToPoco_OverflowingNumber_ThrowsAtlasMappingException()
    {
        var dict = new Dictionary<string, object> { ["Count"] = long.MaxValue };

        Assert.Throws<AtlasMappingException>(() => CreateMapper().Map<DmfCultureTarget>(dict));
    }

    [Fact]
    public void PocoToDict_ObjectPropertyHoldingString_StoresTheString()
    {
        var dict = CreateMapper().Map<Dictionary<string, object>>(new DmfHolder { Payload = "hello" });

        Assert.Equal("hello", dict["Payload"]);
    }

    [Fact]
    public void PocoToDict_ObjectPropertyHoldingInt_StoresTheInt()
    {
        var dict = CreateMapper().Map<Dictionary<string, object>>(new DmfHolder { Payload = 42 });

        Assert.Equal(42, dict["Payload"]);
    }

    [Fact]
    public void PocoToDict_ObjectPropertyHoldingPoco_SerializesTheRuntimeType()
    {
        var dict = CreateMapper().Map<Dictionary<string, object>>(
            new DmfHolder { Payload = new DmfInner { Label = "x", Number = 4 } });

        var nested = Assert.IsAssignableFrom<IDictionary<string, object>>(dict["Payload"]);
        Assert.Equal("x", nested["Label"]);
        Assert.Equal(4, nested["Number"]);
    }

    [Fact]
    public void PocoToDict_ObjectPropertyHoldingEnum_StoresUnderlyingNumber()
    {
        var dict = CreateMapper().Map<Dictionary<string, object>>(new DmfHolder { Payload = DmfStatus.Closed });

        Assert.Equal(2, dict["Payload"]);
    }

    [Fact]
    public void PocoToDict_ObjectPropertyHoldingList_SerializesElements()
    {
        var dict = CreateMapper().Map<Dictionary<string, object>>(
            new DmfHolder { Payload = new List<object> { 1, "two", new DmfInner { Label = "three" } } });

        var list = Assert.IsType<List<object?>>(dict["Payload"]);
        Assert.Equal(1, list[0]);
        Assert.Equal("two", list[1]);
        Assert.Equal("three", Assert.IsAssignableFrom<IDictionary<string, object>>(list[2]!)["Label"]);
    }

    [Fact]
    public void PocoToDict_ObjectPropertyHoldingDictionary_SerializesValues()
    {
        var dict = CreateMapper().Map<Dictionary<string, object>>(
            new DmfHolder { Payload = new Dictionary<int, DmfStatus> { [1] = DmfStatus.Active } });

        var nested = Assert.IsAssignableFrom<IDictionary<string, object>>(dict["Payload"]);
        Assert.Equal(1, nested["1"]);
    }

    [Fact]
    public void PocoToDict_WellKnownScalars_AreStoredAsTheyAre()
    {
        var source = new DmfScalars
        {
            Day = new DateOnly(2026, 1, 2),
            Time = new TimeOnly(3, 4, 5),
            Span = TimeSpan.FromMinutes(5),
            Stamp = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(2)),
            Id = Guid.NewGuid(),
            Amount = 12.5m,
            OptionalDay = new DateOnly(2027, 2, 3),
            Ratio = (Half)1.5f,
        };

        var dict = CreateMapper().Map<Dictionary<string, object>>(source);

        Assert.Equal(source.Day, dict["Day"]);
        Assert.Equal(source.Time, dict["Time"]);
        Assert.Equal(source.Span, dict["Span"]);
        Assert.Equal(source.Stamp, dict["Stamp"]);
        Assert.Equal(source.Id, dict["Id"]);
        Assert.Equal(source.Amount, dict["Amount"]);
        Assert.Equal(source.OptionalDay, dict["OptionalDay"]);
        Assert.Equal(source.Ratio, dict["Ratio"]);
    }

    [Fact]
    public void PocoToDict_WideNumericScalars_AreStoredAsTheyAre()
    {
        var source = new DmfHolder { Payload = Int128.MaxValue };
        var big = new DmfHolder { Payload = new System.Numerics.BigInteger(1) << 100 };
        var unsigned = new DmfHolder { Payload = UInt128.MaxValue };
        var mapper = CreateMapper();

        Assert.Equal(source.Payload, mapper.Map<Dictionary<string, object>>(source)["Payload"]);
        Assert.Equal(big.Payload, mapper.Map<Dictionary<string, object>>(big)["Payload"]);
        Assert.Equal(unsigned.Payload, mapper.Map<Dictionary<string, object>>(unsigned)["Payload"]);
    }

    [Fact]
    public void PocoToDictToPoco_WellKnownScalars_RoundTrip()
    {
        var mapper = CreateMapper();
        var source = new DmfScalars
        {
            Day = new DateOnly(2026, 1, 2),
            Time = new TimeOnly(3, 4, 5),
            Span = TimeSpan.FromMinutes(5),
            Stamp = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(2)),
            Id = Guid.NewGuid(),
            Amount = 12.5m,
            OptionalDay = new DateOnly(2027, 2, 3),
            Payload = "kept",
        };

        var back = mapper.Map<DmfScalars>(mapper.Map<Dictionary<string, object>>(source));

        Assert.Equal(source.Day, back.Day);
        Assert.Equal(source.Time, back.Time);
        Assert.Equal(source.Span, back.Span);
        Assert.Equal(source.Stamp, back.Stamp);
        Assert.Equal(source.Id, back.Id);
        Assert.Equal(source.Amount, back.Amount);
        Assert.Equal(source.OptionalDay, back.OptionalDay);
        Assert.Equal("kept", back.Payload);
    }

    [Fact]
    public void DictToPoco_IsoStringToDateOnlyAndTimeOnly_Converts()
    {
        var dict = new Dictionary<string, object> { ["Day"] = "2026-01-02", ["Time"] = "03:04:05" };

        var poco = WithCulture(NonInvariantCulture, () => CreateMapper().Map<DmfScalars>(dict));

        Assert.Equal(new DateOnly(2026, 1, 2), poco.Day);
        Assert.Equal(new TimeOnly(3, 4, 5), poco.Time);
    }

    [Fact]
    public void PocoToExpando_ObjectPropertyHoldingString_StoresTheString()
    {
        var expando = CreateMapper().Map<ExpandoObject>(new DmfHolder { Payload = "hello" });

        Assert.Equal("hello", ((IDictionary<string, object?>)expando)["Payload"]);
    }

    [Fact]
    public void DictToPoco_NestedErrorInCollectionElement_SurfacesOriginalExceptionType()
    {
        var dict = new Dictionary<string, object>
        {
            ["Kids"] = new List<object> { new Dictionary<string, object> { ["Age"] = "abc" } },
        };

        var ex = Assert.Throws<AtlasMappingException>(() => CreateMapper().Map<DmfParent>(dict));

        Assert.Contains("'Age'", ex.Message);
        Assert.Null(ex.InnerException);
    }

    [Fact]
    public void DictToPoco_NestedErrorInCollectionElement_PreservesOriginalStackTrace()
    {
        var dict = new Dictionary<string, object>
        {
            ["Kids"] = new List<object> { new Dictionary<string, object> { ["Age"] = "abc" } },
        };

        var ex = Assert.Throws<AtlasMappingException>(() => CreateMapper().Map<DmfParent>(dict));

        Assert.Contains("ConvertObjectTo", ex.StackTrace);
    }

    [Fact]
    public void DictToPoco_RegisteredMapForRuntimeType_SurfacesOriginalExceptionType()
    {
        var mapper = new MapperConfiguration(c =>
            c.CreateMap<DmfCounted, string>().ConvertUsing(_ => throw new InvalidOperationException("converter failed")))
            .CreateMapper();
        var dict = new Dictionary<string, object> { ["Name"] = new DmfCounted { Text = "x" } };

        var ex = Assert.Throws<InvalidOperationException>(() => mapper.Map<DmfName>(dict));

        Assert.Equal("converter failed", ex.Message);
    }

    [Fact]
    public void PocoToDict_NestedGetterThrows_SurfacesOriginalExceptionType()
    {
        var source = new DmfThrowingOuter { Inner = new DmfThrowingInner() };

        var ex = Assert.Throws<InvalidOperationException>(
            () => CreateMapper().Map<Dictionary<string, object>>(source));

        Assert.Equal("getter failed", ex.Message);
    }

    [Fact]
    public void DictToPoco_StringForStringList_ThrowsAtlasMappingExceptionNamingTheKey()
    {
        var dict = new Dictionary<string, object> { ["Tags"] = "abc" };

        var ex = Assert.Throws<AtlasMappingException>(() => CreateMapper().Map<DmfTags>(dict));

        Assert.Contains("'Tags'", ex.Message);
    }

    [Fact]
    public void DictToPoco_StringForIntArray_ThrowsAtlasMappingExceptionNamingTheKey()
    {
        var dict = new Dictionary<string, object> { ["Numbers"] = "123" };

        var ex = Assert.Throws<AtlasMappingException>(() => CreateMapper().Map<DmfTags>(dict));

        Assert.Contains("'Numbers'", ex.Message);
    }

    [Fact]
    public void DictToPoco_StringForCharList_IsSplitIntoCharacters()
    {
        var poco = CreateMapper().Map<DmfTags>(new Dictionary<string, object> { ["Chars"] = "abc" });

        Assert.Equal(new[] { 'a', 'b', 'c' }, poco.Chars);
    }

    [Fact]
    public void DictToPoco_StringForCharArray_IsSplitIntoCharacters()
    {
        var poco = CreateMapper().Map<DmfTags>(new Dictionary<string, object> { ["CharArray"] = "abc" });

        Assert.Equal(new[] { 'a', 'b', 'c' }, poco.CharArray);
    }

    [Fact]
    public void DictToPoco_ListForStringList_StillConverts()
    {
        var poco = CreateMapper().Map<DmfTags>(new Dictionary<string, object> { ["Tags"] = new List<object> { "a", "b" } });

        Assert.Equal(new[] { "a", "b" }, poco.Tags);
    }

    [Fact]
    public void DictToPoco_ValidConversions_DoNotThrowInternalExceptions()
    {
        var mapper = new MapperConfiguration(c =>
            c.CreateMap<DmfCounted, string>().ConvertUsing(source => source.Text)).CreateMapper();
        var dict = new Dictionary<string, object>
        {
            ["Name"] = new DmfCounted { Text = "x" },
        };
        mapper.Map<DmfName>(dict);
        var thrown = new List<Type>();
        var threadId = Environment.CurrentManagedThreadId;
        void Record(object? sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
        {
            if (Environment.CurrentManagedThreadId == threadId) thrown.Add(e.Exception.GetType());
        }

        AppDomain.CurrentDomain.FirstChanceException += Record;
        try { mapper.Map<DmfName>(dict); }
        finally { AppDomain.CurrentDomain.FirstChanceException -= Record; }

        Assert.Empty(thrown);
    }

    [Fact]
    public void DictToPoco_ConcurrentNestedMapping_IsThreadSafe()
    {
        var mapper = CreateMapper();
        var failures = new System.Collections.Concurrent.ConcurrentBag<Exception>();

        Parallel.For(0, 200, i =>
        {
            try
            {
                var dict = new Dictionary<string, object>
                {
                    ["Kids"] = new List<object> { new Dictionary<string, object> { ["Age"] = (long)i } },
                    ["Single"] = new Dictionary<string, object> { ["Age"] = i },
                };
                var poco = mapper.Map<DmfParent>(dict);
                if (poco.Kids![0].Age != i || poco.Single!.Age != i) failures.Add(new InvalidOperationException("wrong value"));
            }
            catch (Exception ex) { failures.Add(ex); }
        });

        Assert.Empty(failures);
    }
}
