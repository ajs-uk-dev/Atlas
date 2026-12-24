using Atlas.Internal;

namespace Atlas.Tests;

public class InheritanceFindingsTests
{
    [Fact]
    public void DispatchOrder_UnrelatedSiblingsBetweenBaseAndDerived_MapsToMostDerived()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfRoot, IfRootDto>()
                .Include<IfAlpha, IfAlphaDto>()
                .Include<IfMid, IfMidDto>()
                .Include<IfZeta, IfZetaDto>()
                .Include<IfZz, IfZzDto>();
            c.CreateMap<IfAlpha, IfAlphaDto>();
            c.CreateMap<IfMid, IfMidDto>();
            c.CreateMap<IfZeta, IfZetaDto>();
            c.CreateMap<IfZz, IfZzDto>();
        }).CreateMapper();

        var dto = mapper.Map<IfRoot, IfRootDto>(new IfZeta());

        Assert.IsType<IfZetaDto>(dto);
    }

    [Fact]
    public void DispatchOrder_DerivedBeforeBases_UnrelatedKeepRegistrationOrder()
    {
        var config = new MapperConfiguration(c =>
        {
            c.CreateMap<IfRoot, IfRootDto>()
                .Include<IfZz, IfZzDto>()
                .Include<IfMid, IfMidDto>()
                .Include<IfAlpha, IfAlphaDto>()
                .Include<IfZeta, IfZetaDto>();
            c.CreateMap<IfAlpha, IfAlphaDto>();
            c.CreateMap<IfMid, IfMidDto>();
            c.CreateMap<IfZeta, IfZetaDto>();
            c.CreateMap<IfZz, IfZzDto>();
        });

        var root = config.Internal_Registry.GetTypeMap(new TypePair(typeof(IfRoot), typeof(IfRootDto)))!;

        Assert.Equal(
            [typeof(IfZeta), typeof(IfZz), typeof(IfMid), typeof(IfAlpha)],
            root.IncludedDerived.Select(p => p.Source).ToArray());
    }

    [Fact]
    public void Hooks_DerivedIncludedByTwoAncestors_BaseHooksRunOnce()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfHookA, IfHookADto>().Include<IfHookB, IfHookBDto>().Include<IfHookC, IfHookCDto>()
                .BeforeMap((s, d) => d.Log.Add("A.before"))
                .AfterMap((s, d) => d.Log.Add("A.after"));
            c.CreateMap<IfHookB, IfHookBDto>().Include<IfHookC, IfHookCDto>()
                .BeforeMap((s, d) => d.Log.Add("B.before"))
                .AfterMap((s, d) => d.Log.Add("B.after"));
            c.CreateMap<IfHookC, IfHookCDto>()
                .BeforeMap((s, d) => d.Log.Add("C.before"))
                .AfterMap((s, d) => d.Log.Add("C.after"));
        }).CreateMapper();

        var dto = mapper.Map<IfHookC, IfHookCDto>(new IfHookC());

        Assert.Equal(["A.before", "B.before", "C.before", "C.after", "B.after", "A.after"], dto.Log);
    }

    [Fact]
    public void Hooks_DerivedIncludedByTwoAncestors_ViaIncludeBase_BaseHooksRunOnce()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfHookA, IfHookADto>().BeforeMap((s, d) => d.Log.Add("A.before"));
            c.CreateMap<IfHookB, IfHookBDto>().IncludeBase<IfHookA, IfHookADto>();
            c.CreateMap<IfHookC, IfHookCDto>()
                .IncludeBase<IfHookA, IfHookADto>()
                .IncludeBase<IfHookB, IfHookBDto>();
        }).CreateMapper();

        var dto = mapper.Map<IfHookC, IfHookCDto>(new IfHookC());

        Assert.Equal(["A.before"], dto.Log);
    }

    [Fact]
    public void CtorParam_ForCtorParamOnBase_IsInheritedByDerived()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfCtorBase, IfCtorBaseDto>()
                .ForCtorParam("name", o => o.MapFrom(s => s.Title))
                .Include<IfCtorDerived, IfCtorDerivedDto>();
            c.CreateMap<IfCtorDerived, IfCtorDerivedDto>();
        }).CreateMapper();

        var dto = mapper.Map<IfCtorDerived, IfCtorDerivedDto>(new IfCtorDerived { Title = "t" });

        Assert.Equal("t", dto.Name);
    }

    [Fact]
    public void CtorParam_DerivedOwnForCtorParam_Wins()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfCtorBase, IfCtorBaseDto>()
                .ForCtorParam("name", o => o.MapFrom(s => s.Title))
                .Include<IfCtorDerived, IfCtorDerivedDto>();
            c.CreateMap<IfCtorDerived, IfCtorDerivedDto>()
                .ForCtorParam("name", o => o.MapFrom(s => s.Other));
        }).CreateMapper();

        var dto = mapper.Map<IfCtorDerived, IfCtorDerivedDto>(new IfCtorDerived { Title = "t", Other = "o" });

        Assert.Equal("o", dto.Name);
    }

    [Fact]
    public void ForPath_OnBase_IsInheritedByDerived()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfPathBase, IfPathBaseDto>()
                .ForPath(d => d.Inner.Label, o => o.MapFrom(s => s.Title))
                .Include<IfPathDerived, IfPathDerivedDto>();
            c.CreateMap<IfPathDerived, IfPathDerivedDto>();
        }).CreateMapper();

        var dto = mapper.Map<IfPathDerived, IfPathDerivedDto>(new IfPathDerived { Title = "t" });

        Assert.Equal("t", dto.Inner.Label);
    }

    [Fact]
    public void ForPath_DerivedOwnForPath_Wins()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfPathBase, IfPathBaseDto>()
                .ForPath(d => d.Inner.Label, o => o.MapFrom(s => s.Title))
                .Include<IfPathDerived, IfPathDerivedDto>();
            c.CreateMap<IfPathDerived, IfPathDerivedDto>()
                .ForPath(d => d.Inner.Label, o => o.MapFrom(s => s.Other));
        }).CreateMapper();

        var dto = mapper.Map<IfPathDerived, IfPathDerivedDto>(new IfPathDerived { Title = "t", Other = "o" });

        Assert.Equal("o", dto.Inner.Label);
    }
}

public class IfRoot { }
public class IfAlpha : IfRoot { }
public class IfZeta : IfAlpha { }
public class IfMid : IfRoot { }
public class IfZz : IfRoot { }
public class IfRootDto { }
public class IfAlphaDto : IfRootDto { }
public class IfZetaDto : IfAlphaDto { }
public class IfMidDto : IfRootDto { }
public class IfZzDto : IfRootDto { }

public class IfHookA { }
public class IfHookB : IfHookA { }
public class IfHookC : IfHookB { }
public class IfHookADto { public List<string> Log { get; } = new(); }
public class IfHookBDto : IfHookADto { }
public class IfHookCDto : IfHookBDto { }

public class IfCtorBase { public string Title { get; set; } = ""; public string Other { get; set; } = ""; }
public class IfCtorDerived : IfCtorBase { }
public class IfCtorBaseDto
{
    public IfCtorBaseDto(string name) { Name = name; }
    public string Name { get; }
}
public class IfCtorDerivedDto : IfCtorBaseDto
{
    public IfCtorDerivedDto(string name) : base(name) { }
}

public class IfPathInner { public string Label { get; set; } = ""; }
public class IfPathBase { public string Title { get; set; } = ""; public string Other { get; set; } = ""; }
public class IfPathDerived : IfPathBase { }
public class IfPathBaseDto { public IfPathInner Inner { get; set; } = new(); }
public class IfPathDerivedDto : IfPathBaseDto { }
