using Atlas;

namespace Atlas.Projections.Tests;

public class ProjectionEnumDepthTests
{
    private static MapperConfiguration Config(Action<MapperConfigurationExpression> enumMap, bool list)
    {
        return new MapperConfiguration(c =>
        {
            enumMap(c);
            if (list)
            {
                c.CreateMap<PedLeafListSrc, PedLeafListDto>();
                c.CreateMap<PedMidListSrc, PedMidListDto>();
                c.CreateMap<PedRootListSrc, PedRootListDto>();
            }
            else
            {
                c.CreateMap<PedLeafSrc, PedLeafDto>();
                c.CreateMap<PedMidSrc, PedMidDto>();
                c.CreateMap<PedRootSrc, PedRootDto>();
            }
        });
    }

    [Fact]
    public void ProjectTo_EnumMapWithConvertUsingBeyondDepthCutoff_IsRejected()
    {
        var cfg = Config(c => c.CreateMap<PedSource, PedDestination>().ConvertUsing(s => PedDestination.Two), list: false);

        var ex = Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<PedRootSrc>().AsQueryable().ProjectTo<PedRootDto>(cfg));

        Assert.Contains(ex.Diagnostics, d => d.Reason.Contains("ConvertUsing"));
    }

    [Fact]
    public void ProjectTo_EnumListMapWithConvertUsingBeyondDepthCutoff_IsRejected()
    {
        var cfg = Config(c => c.CreateMap<PedSource, PedDestination>().ConvertUsing(s => PedDestination.Two), list: true);

        var ex = Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<PedRootListSrc>().AsQueryable().ProjectTo<PedRootListDto>(cfg));

        Assert.Contains(ex.Diagnostics, d => d.Reason.Contains("ConvertUsing"));
    }

    [Fact]
    public void ProjectTo_EnumMapWithUnresolvedValuesBeyondDepthCutoff_IsRejected()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PedSource, PedNarrow>();
            c.CreateMap<PedLeafNarrowSrc, PedLeafNarrowDto>();
            c.CreateMap<PedMidNarrowSrc, PedMidNarrowDto>();
            c.CreateMap<PedRootNarrowSrc, PedRootNarrowDto>();
        });

        Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<PedRootNarrowSrc>().AsQueryable().ProjectTo<PedRootNarrowDto>(cfg));
    }

    [Fact]
    public void ProjectTo_ValidEnumMapBeyondDepthCutoff_StillProjects()
    {
        var cfg = Config(c => c.CreateMap<PedSource, PedDestination>(), list: false);
        var source = new[] { new PedRootSrc { Mid = new PedMidSrc { Leaf = new PedLeafSrc { Kind = PedSource.One } } } }.AsQueryable();

        Assert.Equal(PedDestination.One, source.ProjectTo<PedRootDto>(cfg).Single().Mid.Leaf.Kind);
    }
}

public enum PedSource { One = 1, Two = 2 }
public enum PedDestination { One = 1, Two = 2 }
public enum PedNarrow { Only = 1 }
public class PedLeafSrc { public PedSource Kind { get; set; } }
public class PedLeafDto { public PedDestination Kind { get; set; } }
public class PedMidSrc { public PedLeafSrc Leaf { get; set; } = new(); }
public class PedMidDto { public PedLeafDto Leaf { get; set; } = new(); }
public class PedRootSrc { public PedMidSrc Mid { get; set; } = new(); }
public class PedRootDto { public PedMidDto Mid { get; set; } = new(); }
public class PedLeafListSrc { public List<PedSource> Kinds { get; set; } = new(); }
public class PedLeafListDto { public List<PedDestination> Kinds { get; set; } = new(); }
public class PedMidListSrc { public PedLeafListSrc Leaf { get; set; } = new(); }
public class PedMidListDto { public PedLeafListDto Leaf { get; set; } = new(); }
public class PedRootListSrc { public PedMidListSrc Mid { get; set; } = new(); }
public class PedRootListDto { public PedMidListDto Mid { get; set; } = new(); }
public class PedLeafNarrowSrc { public PedSource Kind { get; set; } }
public class PedLeafNarrowDto { public PedNarrow Kind { get; set; } }
public class PedMidNarrowSrc { public PedLeafNarrowSrc Leaf { get; set; } = new(); }
public class PedMidNarrowDto { public PedLeafNarrowDto Leaf { get; set; } = new(); }
public class PedRootNarrowSrc { public PedMidNarrowSrc Mid { get; set; } = new(); }
public class PedRootNarrowDto { public PedMidNarrowDto Mid { get; set; } = new(); }
