namespace Atlas.Tests;

public class ExecutionPlanBuilderCtorParamValueTypeConditionTests
{
    public class Src { public int Age { get; set; } = 5; }

    public class Dst
    {
        public Dst(int age = 42) { Age = age; }
        public int Age { get; }
    }

    [Fact]
    public void CtorParam_ConditionComparingValueTypeToNull_BuildsAndPasses()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<Src, Dst>()
            .ForCtorParam("age", o => { o.MapFrom(s => s.Age); o.Condition((s, v) => v != null); })).CreateMapper();

        Assert.Equal(5, mapper.Map<Src, Dst>(new Src()).Age);
    }

    [Fact]
    public void CtorParam_ConditionOnBoxedValue_FalseUsesDeclaredDefault()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<Src, Dst>()
            .ForCtorParam("age", o => { o.MapFrom(s => s.Age); o.Condition((s, v) => (int)v! > 10); })).CreateMapper();

        Assert.Equal(42, mapper.Map<Src, Dst>(new Src { Age = 5 }).Age);
        Assert.Equal(50, mapper.Map<Src, Dst>(new Src { Age = 50 }).Age);
    }
}
