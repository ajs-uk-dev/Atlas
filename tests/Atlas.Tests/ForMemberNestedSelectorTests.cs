using Atlas.Configuration;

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

    [Fact]
    public void ForMember_SelectorThroughInterfaceConversion_InGenericHelper_IsAccepted()
    {
        var mapper = new MapperConfiguration(c => ConfigureId(c.CreateMap<FmnSrc, FmnIdDto>())).CreateMapper();

        Assert.Equal(5, mapper.Map<FmnSrc, FmnIdDto>(new FmnSrc()).Id);
    }

    [Fact]
    public void ForMember_SelectorWithExplicitCast_IsAccepted()
    {
        var mapper = new MapperConfiguration(c =>
            c.CreateMap<FmnSrc, FmnIdDto>()
                .ForMember(d => ((IFmnHasId)d).Id, o => o.MapFrom(7))).CreateMapper();

        Assert.Equal(7, mapper.Map<FmnSrc, FmnIdDto>(new FmnSrc()).Id);
    }

    [Fact]
    public void ForMember_NestedSelectorBehindCast_IsStillRejected()
    {
        Assert.Throws<ArgumentException>(() => new MapperConfiguration(c =>
            c.CreateMap<FmnSrc, FmnDto>()
                .ForMember(d => ((FmnDto)d).Inner.Name, o => o.MapFrom(s => s.Name))));
    }

    private static void ConfigureId<TSource, TDestination>(IMappingExpression<TSource, TDestination> map)
        where TDestination : IFmnHasId =>
        map.ForMember(d => d.Id, o => o.MapFrom(5));
}

public class FmnSrc { public string Name { get; set; } = ""; }
public class FmnInner { public string Name { get; set; } = ""; }
public class FmnDto
{
    public FmnInner Inner { get; set; } = new();
    public string Label { get; set; } = "";
}

public interface IFmnHasId { int Id { get; set; } }
public class FmnIdDto : IFmnHasId { public int Id { get; set; } }
