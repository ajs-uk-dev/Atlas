using Atlas;

namespace Atlas.Projections.Tests;

public class ProjectionNestedMapFromConverterTests
{
    private static MapperConfiguration ConfigWithConverter(Action<MapperConfigurationExpression> rest) =>
        new(c =>
        {
            c.CreateMap<PnmInnerSrc, PnmInnerDto>().ConvertUsing(s => new PnmInnerDto { Name = "converted" });
            rest(c);
        });

    [Fact]
    public void ProjectTo_NestedConvertUsingReachedByConvention_IsRejected()
    {
        var cfg = ConfigWithConverter(c => c.CreateMap<PnmSrc, PnmConventionDto>());

        var ex = Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<PnmSrc>().AsQueryable().ProjectTo<PnmConventionDto>(cfg));

        Assert.Contains(ex.Diagnostics, d => d.Reason.Contains("ConvertUsing"));
    }

    [Fact]
    public void ProjectTo_NestedConvertUsingReachedThroughMapFrom_IsRejectedLikeConvention()
    {
        var cfg = ConfigWithConverter(c => c.CreateMap<PnmSrc, PnmMapFromDto>()
            .ForMember(d => d.Detail, o => o.MapFrom(s => s.Inner)));

        var ex = Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<PnmSrc>().AsQueryable().ProjectTo<PnmMapFromDto>(cfg));

        var diagnostic = Assert.Single(ex.Diagnostics);
        Assert.Equal(typeof(PnmInnerSrc), diagnostic.SourceType);
        Assert.Equal(typeof(PnmInnerDto), diagnostic.DestinationType);
        Assert.Contains("ConvertUsing", diagnostic.Reason);
    }

    [Fact]
    public void ProjectTo_NestedConvertUsingInCollectionReachedThroughMapFrom_IsRejected()
    {
        var cfg = ConfigWithConverter(c => c.CreateMap<PnmSrc, PnmMapFromListDto>()
            .ForMember(d => d.Details, o => o.MapFrom(s => s.Items)));

        var ex = Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<PnmSrc>().AsQueryable().ProjectTo<PnmMapFromListDto>(cfg));

        Assert.Contains(ex.Diagnostics, d => d.Reason.Contains("ConvertUsing"));
    }

    [Fact]
    public void ProjectTo_NestedMapWithoutConverterReachedThroughMapFrom_StillProjects()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PnmInnerSrc, PnmInnerDto>();
            c.CreateMap<PnmSrc, PnmMapFromDto>().ForMember(d => d.Detail, o => o.MapFrom(s => s.Inner));
        });
        var source = new[] { new PnmSrc { Inner = new PnmInnerSrc { Name = "kept" } } }.AsQueryable();

        var result = source.ProjectTo<PnmMapFromDto>(cfg).Single();

        Assert.Equal("kept", result.Detail.Name);
    }
}

public class PnmInnerSrc { public string Name { get; set; } = ""; }
public class PnmInnerDto { public string Name { get; set; } = ""; }
public class PnmSrc
{
    public PnmInnerSrc Inner { get; set; } = new();
    public List<PnmInnerSrc> Items { get; set; } = new();
}
public class PnmConventionDto { public PnmInnerDto Inner { get; set; } = new(); }
public class PnmMapFromDto { public PnmInnerDto Detail { get; set; } = new(); }
public class PnmMapFromListDto { public List<PnmInnerDto> Details { get; set; } = new(); }
