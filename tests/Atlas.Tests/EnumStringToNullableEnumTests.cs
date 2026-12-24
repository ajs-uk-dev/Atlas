namespace Atlas.Tests;

public class EnumStringToNullableEnumTests
{
    public enum Color { Red, Green }

    public class StrSrc { public string? Color { get; set; } }
    public class NullableDst { public Color? Color { get; set; } }
    public class PlainDst { public Color Color { get; set; } }

    private static int _calls;

    private static string? Touch(string? value)
    {
        Interlocked.Increment(ref _calls);
        return value;
    }

    [Fact]
    public void StringToNullableEnum_DefinedName_Maps()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<StrSrc, NullableDst>()).CreateMapper();

        Assert.Equal(EnumStringToNullableEnumTests.Color.Green, mapper.Map<StrSrc, NullableDst>(new StrSrc { Color = "Green" }).Color);
    }

    [Fact]
    public void StringToNullableEnum_NullString_GivesNull()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<StrSrc, NullableDst>()).CreateMapper();

        Assert.Null(mapper.Map<StrSrc, NullableDst>(new StrSrc { Color = null }).Color);
    }

    [Fact]
    public void StringToNullableEnum_UnknownName_ThrowsSameMessageAsNonNullable()
    {
        var nullableMapper = new MapperConfiguration(c => c.CreateMap<StrSrc, NullableDst>()).CreateMapper();
        var plainMapper = new MapperConfiguration(c => c.CreateMap<StrSrc, PlainDst>()).CreateMapper();
        var source = new StrSrc { Color = "Purple" };

        var nullableEx = Assert.Throws<AtlasMappingException>(() => nullableMapper.Map<StrSrc, NullableDst>(source));
        var plainEx = Assert.Throws<AtlasMappingException>(() => plainMapper.Map<StrSrc, PlainDst>(source));

        Assert.Equal(plainEx.Message, nullableEx.Message);
    }

    [Fact]
    public void StringToEnum_NullString_ThrowsForNonNullableDestination()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<StrSrc, PlainDst>()).CreateMapper();

        var ex = Assert.Throws<AtlasMappingException>(() => mapper.Map<StrSrc, PlainDst>(new StrSrc { Color = null }));

        Assert.Equal("Cannot map null string to enum type Color.", ex.Message);
    }

    [Fact]
    public void StringToEnum_MapFromExpression_IsEvaluatedOnce()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<StrSrc, PlainDst>()
            .ForMember(d => d.Color, o => o.MapFrom(s => Touch(s.Color)))).CreateMapper();

        _calls = 0;
        var dst = mapper.Map<StrSrc, PlainDst>(new StrSrc { Color = "Green" });

        Assert.Equal(EnumStringToNullableEnumTests.Color.Green, dst.Color);
        Assert.Equal(1, _calls);
    }

    [Fact]
    public void StringToEnum_MapFromExpression_UnknownName_IsEvaluatedOnce()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<StrSrc, PlainDst>()
            .ForMember(d => d.Color, o => o.MapFrom(s => Touch(s.Color)))).CreateMapper();

        _calls = 0;
        Assert.Throws<AtlasMappingException>(() => mapper.Map<StrSrc, PlainDst>(new StrSrc { Color = "Purple" }));

        Assert.Equal(1, _calls);
    }
}
