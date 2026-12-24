namespace Atlas.Tests;

public class ForMemberNestedSelectorTests
{
    [Fact]
    public void ForMember_NestedSelector_IsRejectedWhenConfigured()
    {
        var ex = Assert.Throws<ArgumentException>(() => new MapperConfiguration(c =>
            c.CreateMap<FmnSrc, FmnDto>()
                .ForMember(d => d.Inner.Name, o => o.MapFrom(s => s.Name))));

        Assert.Contains("ForPath", ex.Message);
    }

    [Fact]
    public void ForMember_SelectorOnCapturedObject_IsRejectedWhenConfigured()
    {
        var other = new FmnDto();

        Assert.Throws<ArgumentException>(() => new MapperConfiguration(c =>
            c.CreateMap<FmnSrc, FmnDto>()
                .ForMember(d => other.Inner, o => o.Ignore())));
    }

    [Fact]
    public void ForMember_SingleLevelSelector_StillAccepted()
    {
        var mapper = new MapperConfiguration(c =>
            c.CreateMap<FmnSrc, FmnDto>()
                .ForMember(d => d.Label, o => o.MapFrom(s => s.Name))).CreateMapper();

        Assert.Equal("n", mapper.Map<FmnSrc, FmnDto>(new FmnSrc { Name = "n" }).Label);
    }

    [Fact]
    public void ForPath_NestedSelector_StillAccepted()
    {
        var mapper = new MapperConfiguration(c =>
            c.CreateMap<FmnSrc, FmnDto>()
                .ForPath(d => d.Inner.Name, o => o.MapFrom(s => s.Name))).CreateMapper();

        Assert.Equal("n", mapper.Map<FmnSrc, FmnDto>(new FmnSrc { Name = "n" }).Inner.Name);
    }
}

public class FmnSrc { public string Name { get; set; } = ""; }
public class FmnInner { public string Name { get; set; } = ""; }
public class FmnDto
{
    public FmnInner Inner { get; set; } = new();
    public string Label { get; set; } = "";
}
