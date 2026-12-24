namespace Atlas.Tests;

public class ExecutionPlanBuilderNullableToNonNullableTests
{
    public enum Level { Low = 1, High = 2 }

    public class IntSrc { public int? Value { get; set; } }
    public class IntDst { public int Value { get; set; } = -1; }
    public class EnumSrc { public Level? Value { get; set; } }
    public class EnumDst { public Level Value { get; set; } = Level.High; }
    public class DateSrc { public DateTime? Value { get; set; } }
    public class DateDst { public DateTime Value { get; set; } = DateTime.MaxValue; }
    public class LongDst { public long Value { get; set; } = -1; }

    private static int _calls;

    private static int? Touch(int? value)
    {
        Interlocked.Increment(ref _calls);
        return value;
    }

    private static IMapper Create(Action<MapperConfigurationExpression> configure) =>
        new MapperConfiguration(configure).CreateMapper();

    [Fact]
    public void ExplicitMapFrom_NullableIntToInt_NullGivesDefault()
    {
        var mapper = Create(c => c.CreateMap<IntSrc, IntDst>().ForMember(d => d.Value, o => o.MapFrom(s => s.Value)));

        Assert.Equal(0, mapper.Map<IntSrc, IntDst>(new IntSrc { Value = null }).Value);
        Assert.Equal(7, mapper.Map<IntSrc, IntDst>(new IntSrc { Value = 7 }).Value);
    }

    [Fact]
    public void ExplicitMapFrom_NullableIntToLong_NullGivesDefault()
    {
        var mapper = Create(c => c.CreateMap<IntSrc, LongDst>().ForMember(d => d.Value, o => o.MapFrom(s => s.Value)));

        Assert.Equal(0L, mapper.Map<IntSrc, LongDst>(new IntSrc { Value = null }).Value);
        Assert.Equal(7L, mapper.Map<IntSrc, LongDst>(new IntSrc { Value = 7 }).Value);
    }

    [Fact]
    public void ExplicitMapFrom_NullableEnumToSameEnum_NullGivesDefault()
    {
        var mapper = Create(c => c.CreateMap<EnumSrc, EnumDst>().ForMember(d => d.Value, o => o.MapFrom(s => s.Value)));

        Assert.Equal((Level)0, mapper.Map<EnumSrc, EnumDst>(new EnumSrc { Value = null }).Value);
        Assert.Equal(Level.Low, mapper.Map<EnumSrc, EnumDst>(new EnumSrc { Value = Level.Low }).Value);
    }

    [Fact]
    public void ExplicitMapFrom_NullableDateTimeToDateTime_NullGivesDefault()
    {
        var mapper = Create(c => c.CreateMap<DateSrc, DateDst>().ForMember(d => d.Value, o => o.MapFrom(s => s.Value)));
        var date = new DateTime(2026, 1, 2);

        Assert.Equal(default, mapper.Map<DateSrc, DateDst>(new DateSrc { Value = null }).Value);
        Assert.Equal(date, mapper.Map<DateSrc, DateDst>(new DateSrc { Value = date }).Value);
    }

    [Fact]
    public void UpdatePath_NullableIntToInt_NullGivesDefault()
    {
        var mapper = Create(c => c.CreateMap<IntSrc, IntDst>().ForMember(d => d.Value, o => o.MapFrom(s => s.Value)));
        var dst = new IntDst { Value = 5 };

        mapper.Map(new IntSrc { Value = null }, dst);

        Assert.Equal(0, dst.Value);
    }

    [Fact]
    public void ExplicitMapFrom_NullableIntToInt_EvaluatesSourceOnce()
    {
        var mapper = Create(c => c.CreateMap<IntSrc, IntDst>().ForMember(d => d.Value, o => o.MapFrom(s => Touch(s.Value))));

        _calls = 0;
        mapper.Map<IntSrc, IntDst>(new IntSrc { Value = 3 });

        Assert.Equal(1, _calls);
    }
}
