namespace Atlas.Tests;

public class ExecutionPlanBuilderStructDestinationTests
{
    public class Src { public int X { get; set; } = 3; public string Label { get; set; } = "p"; }
    public struct Pt { public int X { get; set; } public string? Label { get; set; } }

    public struct WithCtor
    {
        public WithCtor(int x) { X = x; Label = null; }
        public int X { get; }
        public string? Label { get; set; }
    }

    [Fact]
    public void StructDestinationWithoutExplicitConstructor_MapsMembersOntoDefault()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<Src, Pt>()).CreateMapper();

        var pt = mapper.Map<Src, Pt>(new Src());

        Assert.Equal(3, pt.X);
        Assert.Equal("p", pt.Label);
    }

    [Fact]
    public void StructDestinationWithExplicitConstructor_StillUsesConstructor()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<Src, WithCtor>()).CreateMapper();

        var value = mapper.Map<Src, WithCtor>(new Src());

        Assert.Equal(3, value.X);
        Assert.Equal("p", value.Label);
    }

    [Fact]
    public void StructDestination_ObjectOverload_Maps()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<Src, Pt>()).CreateMapper();

        Assert.Equal(3, mapper.Map<Pt>(new Src()).X);
    }

    [Fact]
    public void StructDestination_UpdateInPlace_DoesNotThrow()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<Src, Pt>()).CreateMapper();

        var exception = Record.Exception(() => mapper.Map(new Src(), new Pt()));

        Assert.Null(exception);
    }
}
