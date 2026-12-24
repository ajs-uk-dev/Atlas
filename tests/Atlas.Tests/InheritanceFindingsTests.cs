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
    public void DispatchOrder_OnlyDerivedBeforeBaseIsConstrained_RestKeepsRegistrationOrder()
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
            [typeof(IfZz), typeof(IfMid), typeof(IfZeta), typeof(IfAlpha)],
            root.IncludedDerived.Select(p => p.Source).ToArray());
    }

    [Fact]
    public void DispatchOrder_ObjectImplementingTwoUnrelatedInterfaces_MapsToFirstRegistered()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<object, IfIfaceDto>()
                .Include<IIfShallow, IfShallowDto>()
                .Include<IIfDeep, IfDeepDto>();
            c.CreateMap<IIfShallow, IfShallowDto>();
            c.CreateMap<IIfDeep, IfDeepDto>();
        }).CreateMapper();

        var dto = mapper.Map<object, IfIfaceDto>(new IfBothInterfaces());

        Assert.IsType<IfShallowDto>(dto);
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

    [Fact]
    public void ForPath_Inherited_DoesNotOverrideDerivedMemberMapFromOnTopMember()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfOvSrc, IfOvDto>()
                .ForPath(d => d.Inner!.Label, o => o.MapFrom(s => "base"))
                .Include<IfOvDerivedSrc, IfOvDerivedDto>();
            c.CreateMap<IfOvDerivedSrc, IfOvDerivedDto>()
                .ForMember(d => d.Inner, o => o.MapFrom(s => s.Own));
        }).CreateMapper();
        var source = new IfOvDerivedSrc { Own = new IfPathInner { Label = "own" } };

        var dto = mapper.Map<IfOvDerivedSrc, IfOvDerivedDto>(source);

        Assert.Same(source.Own, dto.Inner);
        Assert.Equal("own", source.Own.Label);
    }

    [Fact]
    public void ForPath_Inherited_DoesNotOverrideDerivedIgnoreOnTopMember()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfOvSrc, IfOvDto>()
                .ForPath(d => d.Inner!.Label, o => o.MapFrom(s => "base"))
                .Include<IfOvDerivedSrc, IfOvDerivedDto>();
            c.CreateMap<IfOvDerivedSrc, IfOvDerivedDto>()
                .ForMember(d => d.Inner, o => o.Ignore());
        }).CreateMapper();

        var dto = mapper.Map<IfOvDerivedSrc, IfOvDerivedDto>(new IfOvDerivedSrc());

        Assert.Null(dto.Inner);
    }

    [Fact]
    public void ForPath_Inherited_DoesNotOverrideDerivedLongerPathUnderIt()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfOvSrc, IfDeepPathDto>()
                .ForPath(d => d.Inner!.Leaf, o => o.MapFrom(s => new IfDeepLeaf { Name = "base" }))
                .Include<IfOvDerivedSrc, IfDeepPathDerivedDto>();
            c.CreateMap<IfOvDerivedSrc, IfDeepPathDerivedDto>()
                .ForPath(d => d.Inner!.Leaf!.Name, o => o.MapFrom(s => s.Title));
        }).CreateMapper();

        var dto = mapper.Map<IfOvDerivedSrc, IfDeepPathDerivedDto>(new IfOvDerivedSrc { Title = "own" });

        Assert.Equal("own", dto.Inner!.Leaf!.Name);
    }

    [Fact]
    public void ForPath_Inherited_ConventionResolvedDerivedBindingDoesNotBlock()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfOvSrc, IfOvDto>()
                .ForPath(d => d.Inner!.Label, o => o.MapFrom(s => "base"))
                .Include<IfOvDerivedSrc, IfOvDerivedDto>();
            c.CreateMap<IfOvDerivedSrc, IfOvDerivedDto>();
        }).CreateMapper();

        var dto = mapper.Map<IfOvDerivedSrc, IfOvDerivedDto>(new IfOvDerivedSrc());

        Assert.Equal("base", dto.Inner!.Label);
    }

    [Fact]
    public void CtorParam_DerivedWithoutThatParameter_FallsBackToProperty()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfRecSrc, IfRecBase>()
                .ForCtorParam("Name", o => o.MapFrom(s => "base:" + s.Name))
                .Include<IfRecDerivedSrc, IfRecDerived>();
            c.CreateMap<IfRecDerivedSrc, IfRecDerived>();
        }).CreateMapper();

        var dto = mapper.Map<IfRecDerivedSrc, IfRecDerived>(new IfRecDerivedSrc { Name = "n" });

        Assert.Equal("base:n", dto.Name);
    }

    [Fact]
    public void CtorParam_ParameterOnlyOnUnusedConstructor_FallsBackToProperty()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfRecSrc, IfPlanBaseDto>()
                .ForCtorParam("name", o => o.MapFrom(s => "base:" + s.Name))
                .Include<IfRecDerivedSrc, IfPlanDerivedDto>();
            c.CreateMap<IfRecDerivedSrc, IfPlanDerivedDto>();
        }).CreateMapper();

        var dto = mapper.Map<IfRecDerivedSrc, IfPlanDerivedDto>(new IfRecDerivedSrc { Name = "n" });

        Assert.Equal("base:n", dto.Name);
    }

    [Fact]
    public void Hooks_TrueDiamond_BaseHookRunsOnce()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfDiaSrc, IfDiaBaseDto>()
                .Include<IfDiaDerivedSrc, IfDiaBaseDto>()
                .Include<IfDiaSrc, IfDiaDerivedDto>()
                .BeforeMap((s, d) => d.Log.Add("root"));
            c.CreateMap<IfDiaDerivedSrc, IfDiaBaseDto>().Include<IfDiaDerivedSrc, IfDiaDerivedDto>();
            c.CreateMap<IfDiaSrc, IfDiaDerivedDto>().Include<IfDiaDerivedSrc, IfDiaDerivedDto>();
            c.CreateMap<IfDiaDerivedSrc, IfDiaDerivedDto>();
        }).CreateMapper();

        var dto = mapper.Map<IfDiaDerivedSrc, IfDiaDerivedDto>(new IfDiaDerivedSrc());

        Assert.Equal(["root"], dto.Log);
    }

    [Fact]
    public void Hooks_RegisteredTwiceOnPurpose_RunTwice()
    {
        Action<IfHookA, IfHookADto> hook = (s, d) => d.Log.Add("twice");
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfHookA, IfHookADto>().Include<IfHookB, IfHookBDto>().BeforeMap(hook).BeforeMap(hook);
            c.CreateMap<IfHookB, IfHookBDto>();
        }).CreateMapper();

        var dto = mapper.Map<IfHookB, IfHookBDto>(new IfHookB());

        Assert.Equal(["twice", "twice"], dto.Log);
    }

    [Fact]
    public void ForPath_Inherited_WithBaseParentMemberMapFrom_BehavesLikeBaseMap()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfRpSrc, IfRpDto>()
                .ForMember(d => d.Inner, o => o.MapFrom(s => new IfRpInner { X = 1 }))
                .ForPath(d => d.Inner!.X, o => o.MapFrom(s => 99))
                .Include<IfRpDerivedSrc, IfRpDerivedDto>();
            c.CreateMap<IfRpDerivedSrc, IfRpDerivedDto>();
        }).CreateMapper();

        Assert.Equal(99, mapper.Map<IfRpSrc, IfRpDto>(new IfRpSrc()).Inner!.X);
        Assert.Equal(99, mapper.Map<IfRpDerivedSrc, IfRpDerivedDto>(new IfRpDerivedSrc()).Inner!.X);
    }

    [Fact]
    public void ForPath_Inherited_WithBaseParentMemberIgnore_BehavesLikeBaseMap()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfRpSrc, IfRpDto>()
                .ForMember(d => d.Inner, o => o.Ignore())
                .ForPath(d => d.Inner!.X, o => o.MapFrom(s => 99))
                .Include<IfRpDerivedSrc, IfRpDerivedDto>();
            c.CreateMap<IfRpDerivedSrc, IfRpDerivedDto>();
        }).CreateMapper();

        Assert.Equal(99, mapper.Map<IfRpSrc, IfRpDto>(new IfRpSrc()).Inner!.X);
        Assert.Equal(99, mapper.Map<IfRpDerivedSrc, IfRpDerivedDto>(new IfRpDerivedSrc()).Inner!.X);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CtorParam_FallingBackToProperty_LosesToBasePropertyBinding_InEitherCallOrder(bool ctorFirst)
    {
        var mapper = new MapperConfiguration(c =>
        {
            var map = c.CreateMap<IfRecSrc, IfCmDto>();
            if (ctorFirst)
                map.ForCtorParam("name", o => o.MapFrom(s => "ctor")).ForMember(d => d.Name, o => o.MapFrom(s => "member"));
            else
                map.ForMember(d => d.Name, o => o.MapFrom(s => "member")).ForCtorParam("name", o => o.MapFrom(s => "ctor"));
            map.Include<IfRecDerivedSrc, IfCmDerivedDto>();
            c.CreateMap<IfRecDerivedSrc, IfCmDerivedDto>();
        }).CreateMapper();

        Assert.Equal("member", mapper.Map<IfRecSrc, IfCmDto>(new IfRecSrc()).Name);
        Assert.Equal("member", mapper.Map<IfRecDerivedSrc, IfCmDerivedDto>(new IfRecDerivedSrc()).Name);
    }

    [Fact]
    public void CtorParam_FallingBackToProperty_LosesToDerivedOwnPropertyBinding()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<IfRecSrc, IfCmDto>()
                .ForCtorParam("name", o => o.MapFrom(s => "ctor"))
                .Include<IfRecDerivedSrc, IfCmDerivedDto>();
            c.CreateMap<IfRecDerivedSrc, IfCmDerivedDto>()
                .ForMember(d => d.Name, o => o.MapFrom(s => "own"));
        }).CreateMapper();

        Assert.Equal("own", mapper.Map<IfRecDerivedSrc, IfCmDerivedDto>(new IfRecDerivedSrc()).Name);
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

public class IfOvSrc { public string Title { get; set; } = ""; }
public class IfOvDerivedSrc : IfOvSrc { public IfPathInner Own { get; set; } = new(); }
public class IfOvDto { public IfPathInner? Inner { get; set; } }
public class IfOvDerivedDto : IfOvDto { }
public class IfDeepLeaf { public string Name { get; set; } = ""; }
public class IfDeepInner { public IfDeepLeaf? Leaf { get; set; } }
public class IfDeepPathDto { public IfDeepInner? Inner { get; set; } }
public class IfDeepPathDerivedDto : IfDeepPathDto { }

public record IfRecBase(string Name);
public record IfRecDerived() : IfRecBase("");
public class IfRecSrc { public string Name { get; set; } = ""; }
public class IfRecDerivedSrc : IfRecSrc { }
public class IfPlanBaseDto
{
    public IfPlanBaseDto(string name) { Name = name; }
    public string Name { get; set; }
}
public class IfPlanDerivedDto : IfPlanBaseDto
{
    public IfPlanDerivedDto() : base("") { }
    public IfPlanDerivedDto(string name) : base(name) { }
}

public class IfDiaSrc { }
public class IfDiaDerivedSrc : IfDiaSrc { }
public class IfDiaBaseDto { public List<string> Log { get; } = new(); }
public class IfDiaDerivedDto : IfDiaBaseDto { }

public interface IIfShallow { }
public interface IIfBase { }
public interface IIfDeep : IIfBase { }
public class IfBothInterfaces : IIfShallow, IIfDeep { }
public class IfIfaceDto { }
public class IfShallowDto : IfIfaceDto { }
public class IfDeepDto : IfIfaceDto { }

public class IfRpInner { public int X { get; set; } }
public class IfRpSrc { }
public class IfRpDerivedSrc : IfRpSrc { }
public class IfRpDto { public IfRpInner? Inner { get; set; } }
public class IfRpDerivedDto : IfRpDto { }

public class IfCmDto
{
    public IfCmDto(string name) { Name = name; }
    public string Name { get; set; }
}
public class IfCmDerivedDto : IfCmDto
{
    public IfCmDerivedDto() : base("") { }
}
