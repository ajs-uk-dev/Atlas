namespace Atlas.Tests;

public class ExecutionPlanBuilderUpdateDispatchTests
{
    public class Src { public string Name { get; set; } = "src"; }
    public class Dst { public string Name { get; set; } = ""; }

    public class BaseSrc { public string Name { get; set; } = "b"; }
    public class DerivedSrc : BaseSrc { public string? Extra { get; set; } }
    public class BaseDst { public string Name { get; set; } = ""; }
    public class DerivedDst : BaseDst { public string? Extra { get; set; } }

    public sealed class InPlaceConverter : ITypeConverter<Src, Dst>
    {
        public Dst Convert(Src source, Dst destination)
        {
            destination.Name = "converted:" + source.Name;
            return destination;
        }
    }

    [Fact]
    public void Update_WithTypedConverter_PassesTheExistingDestinationToTheConverter()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<Src, Dst>().ConvertUsing<InPlaceConverter>()).CreateMapper();
        var dest = new Dst { Name = "original" };

        mapper.Map(new Src { Name = "s" }, dest);

        Assert.Equal("converted:s", dest.Name);
    }

    [Fact]
    public void Update_WithDelegateConverter_ThrowsBecauseTheResultCannotReachTheCaller()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<Src, Dst>()
            .ConvertUsing(s => new Dst { Name = "converted" })).CreateMapper();
        var dest = new Dst { Name = "original" };

        var ex = Assert.Throws<AtlasMappingException>(() => mapper.Map(new Src(), dest));

        Assert.Contains(nameof(Src), ex.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(Dst), ex.Message, StringComparison.Ordinal);
        Assert.Equal("original", dest.Name);
    }

    [Fact]
    public void Create_WithDelegateConverter_StillReturnsTheConverterResult()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<Src, Dst>()
            .ConvertUsing(s => new Dst { Name = "converted" })).CreateMapper();

        Assert.Equal("converted", mapper.Map<Src, Dst>(new Src()).Name);
    }

    [Fact]
    public void Update_RuntimeSourceMatchesIncludedMap_UsesDerivedPlan()
    {
        var mapper = CreateInheritanceMapper();
        var dest = new DerivedDst();

        mapper.Map<BaseSrc, BaseDst>(new DerivedSrc { Name = "n", Extra = "x" }, dest);

        Assert.Equal("n", dest.Name);
        Assert.Equal("x", dest.Extra);
    }

    [Fact]
    public void Update_RuntimeSourceMatchesButDestinationIsOnlyBase_UsesRequestedPlan()
    {
        var mapper = CreateInheritanceMapper();
        var dest = new BaseDst();

        mapper.Map<BaseSrc, BaseDst>(new DerivedSrc { Name = "n", Extra = "x" }, dest);

        Assert.Equal("n", dest.Name);
    }

    [Fact]
    public void Update_RuntimeSourceIsBase_UsesRequestedPlan()
    {
        var mapper = CreateInheritanceMapper();
        var dest = new DerivedDst { Extra = "keep" };

        mapper.Map<BaseSrc, BaseDst>(new BaseSrc { Name = "n" }, dest);

        Assert.Equal("n", dest.Name);
        Assert.Equal("keep", dest.Extra);
    }

    private static IMapper CreateInheritanceMapper() =>
        new MapperConfiguration(c =>
        {
            c.CreateMap<BaseSrc, BaseDst>().Include<DerivedSrc, DerivedDst>();
            c.CreateMap<DerivedSrc, DerivedDst>();
        }).CreateMapper();
}
