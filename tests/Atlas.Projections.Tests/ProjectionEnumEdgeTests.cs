using Atlas;

namespace Atlas.Projections.Tests;

public class ProjectionEnumEdgeTests
{
    private const int UndefinedValue = 99;

    private static PeeEnt[] Rows(params PeeSource[] values) =>
        values.Select(v => new PeeEnt { Kind = v }).ToArray();

    [Fact]
    public void ProjectTo_UndefinedSourceValueWithFallback_ProjectsToFallback()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PeeSource, PeeDestination>().WithFallback(PeeDestination.Other);
            c.CreateMap<PeeEnt, PeeDto>();
        });

        var result = Rows((PeeSource)UndefinedValue, PeeSource.One).AsQueryable().ProjectTo<PeeDto>(cfg).ToList();

        Assert.Equal(PeeDestination.Other, result[0].Kind);
        Assert.Equal(PeeDestination.One, result[1].Kind);
    }

    [Fact]
    public void ProjectTo_UndefinedSourceValueWithoutFallback_PassesRawValueThrough()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PeeSource, PeeDestination>();
            c.CreateMap<PeeEnt, PeeDto>();
        });

        var result = Rows((PeeSource)UndefinedValue, PeeSource.Two).AsQueryable().ProjectTo<PeeDto>(cfg).ToList();

        Assert.Equal((PeeDestination)UndefinedValue, result[0].Kind);
        Assert.Equal(PeeDestination.Two, result[1].Kind);
    }

    [Fact]
    public void ProjectTo_ListOfMappedEnums_ProjectsEachElement_ByConvention()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PeeSource, PeeDestination>().MapValue(PeeSource.One, PeeDestination.Other);
            c.CreateMap<PeeListEnt, PeeListDto>();
        });
        var source = new[] { new PeeListEnt { Kinds = { PeeSource.One, PeeSource.Two } } }.AsQueryable();

        var result = source.ProjectTo<PeeListDto>(cfg).Single();

        Assert.Equal(new[] { PeeDestination.Other, PeeDestination.Two }, result.Kinds);
    }

    [Fact]
    public void ProjectTo_ListOfMappedEnums_ProjectsEachElement_ThroughMapFrom()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PeeSource, PeeDestination>();
            c.CreateMap<PeeListEnt, PeeRenamedListDto>(MemberList.None)
                .ForMember(d => d.Categories, o => o.MapFrom(s => s.Kinds));
        });
        var source = new[] { new PeeListEnt { Kinds = { PeeSource.One, PeeSource.Two } } }.AsQueryable();

        var result = source.ProjectTo<PeeRenamedListDto>(cfg).Single();

        Assert.Equal(new[] { PeeDestination.One, PeeDestination.Two }, result.Categories);
    }

    [Fact]
    public void ProjectTo_ArrayOfMappedEnums_ProjectsEachElement()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PeeSource, PeeDestination>();
            c.CreateMap<PeeListEnt, PeeArrayDto>(MemberList.None)
                .ForMember(d => d.Kinds, o => o.MapFrom(s => s.Kinds));
        });
        var source = new[] { new PeeListEnt { Kinds = { PeeSource.Two } } }.AsQueryable();

        Assert.Equal(new[] { PeeDestination.Two }, source.ProjectTo<PeeArrayDto>(cfg).Single().Kinds);
    }

    [Fact]
    public void ProjectTo_NullableEnumShapes_MatchInMemoryMap()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PeeSource, PeeDestination>();
            c.CreateMap<PeeNullableEnt, PeeNullableDto>();
        });
        var mapper = cfg.CreateMapper();
        var rows = new[]
        {
            new PeeNullableEnt { Both = PeeSource.One, ToPlain = PeeSource.Two, FromPlain = PeeSource.One },
            new PeeNullableEnt { Both = null, ToPlain = null, FromPlain = PeeSource.Two },
        };

        var projected = rows.AsQueryable().ProjectTo<PeeNullableDto>(cfg).ToList();

        for (var i = 0; i < rows.Length; i++)
        {
            var expected = mapper.Map<PeeNullableEnt, PeeNullableDto>(rows[i]);
            Assert.Equal(expected.Both, projected[i].Both);
            Assert.Equal(expected.ToPlain, projected[i].ToPlain);
            Assert.Equal(expected.FromPlain, projected[i].FromPlain);
        }
        Assert.Null(projected[1].Both);
    }

    [Fact]
    public void ProjectTo_NullableEnumShapesOfOverriddenMap_FollowInMemoryDefaultConfiguration()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PeeSource, PeeDestination>().MapValue(PeeSource.One, PeeDestination.Other);
            c.CreateMap<PeeNullableEnt, PeeNullableDto>();
        });
        var mapper = cfg.CreateMapper();
        var row = new PeeNullableEnt { Both = PeeSource.One, ToPlain = PeeSource.One, FromPlain = PeeSource.One };

        var projected = new[] { row }.AsQueryable().ProjectTo<PeeNullableDto>(cfg).Single();

        var expected = mapper.Map<PeeNullableEnt, PeeNullableDto>(row);
        Assert.Equal(expected.Both, projected.Both);
        Assert.Equal(expected.ToPlain, projected.ToPlain);
        Assert.Equal(expected.FromPlain, projected.FromPlain);
    }

    [Fact]
    public void ProjectTo_NullableEnumShapeWithUncoveredValues_IsRejectedByValidator()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PeeSource, PeeNarrow>().WithFallback(PeeNarrow.Only);
            c.CreateMap<PeeNarrowEnt, PeeNarrowDto>();
        });

        var ex = Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<PeeNarrowEnt>().AsQueryable().ProjectTo<PeeNarrowDto>(cfg));

        Assert.Contains(ex.Diagnostics, d => d.Reason.Contains("Two"));
    }
}

public enum PeeSource { One = 1, Two = 2 }
public enum PeeDestination { One = 1, Two = 2, Other = 50 }
public enum PeeNarrow { Only = 1 }
public class PeeEnt { public PeeSource Kind { get; set; } }
public class PeeDto { public PeeDestination Kind { get; set; } }
public class PeeListEnt { public List<PeeSource> Kinds { get; set; } = new(); }
public class PeeListDto { public List<PeeDestination> Kinds { get; set; } = new(); }
public class PeeRenamedListDto { public List<PeeDestination> Categories { get; set; } = new(); }
public class PeeArrayDto { public PeeDestination[] Kinds { get; set; } = Array.Empty<PeeDestination>(); }
public class PeeNullableEnt
{
    public PeeSource? Both { get; set; }
    public PeeSource? ToPlain { get; set; }
    public PeeSource FromPlain { get; set; }
}
public class PeeNullableDto
{
    public PeeDestination? Both { get; set; }
    public PeeDestination ToPlain { get; set; }
    public PeeDestination? FromPlain { get; set; }
}
public class PeeNarrowEnt { public PeeSource? Kind { get; set; } }
public class PeeNarrowDto { public PeeNarrow? Kind { get; set; } }
