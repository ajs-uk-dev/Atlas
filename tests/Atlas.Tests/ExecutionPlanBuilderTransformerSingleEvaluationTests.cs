namespace Atlas.Tests;

public class ExecutionPlanBuilderTransformerSingleEvaluationTests
{
    public class Src { public string Name { get; set; } = " x "; }
    public class Dst { public string Name { get; set; } = ""; }

    private static int _calls;

    private static string Touch(string value)
    {
        Interlocked.Increment(ref _calls);
        return value;
    }

    [Fact]
    public void Transformer_UsingParameterTwice_EvaluatesMapFromOnce()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<Src, Dst>()
            .ForMember(d => d.Name, o => o.MapFrom(s => Touch(s.Name)))
            .AddTransform<string>(s => s == null ? null! : s.Trim())).CreateMapper();

        _calls = 0;
        var dst = mapper.Map<Src, Dst>(new Src());

        Assert.Equal("x", dst.Name);
        Assert.Equal(1, _calls);
    }

    [Fact]
    public void TwoTransformers_ApplyInOrder_AndEvaluateMapFromOnce()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<Src, Dst>()
            .ForMember(d => d.Name, o => o.MapFrom(s => Touch(s.Name)))
            .AddTransform<string>(s => s == null ? null! : s.Trim())
            .AddTransform<string>(s => s + s)).CreateMapper();

        _calls = 0;
        var dst = mapper.Map<Src, Dst>(new Src());

        Assert.Equal("xx", dst.Name);
        Assert.Equal(1, _calls);
    }

    [Fact]
    public void Transformer_OnUpdatePath_EvaluatesMapFromOnce()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<Src, Dst>()
            .ForMember(d => d.Name, o => o.MapFrom(s => Touch(s.Name)))
            .AddTransform<string>(s => s == null ? null! : s.Trim())).CreateMapper();
        var dst = new Dst();

        _calls = 0;
        mapper.Map(new Src(), dst);

        Assert.Equal("x", dst.Name);
        Assert.Equal(1, _calls);
    }
}
