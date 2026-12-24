using Atlas;

namespace Atlas.Projections.Tests;

public class ProjectionEnumMapTests
{
    private static List<PemDto> Project(MapperConfiguration cfg, params PemEnt[] items) =>
        items.AsQueryable().ProjectTo<PemDto>(cfg).ToList();

    private static PemEnt[] AllSourceValues() =>
        Enum.GetValues<PemSource>().Select(v => new PemEnt { Kind = v }).ToArray();

    [Fact]
    public void ProjectTo_RegisteredEnumMapByValue_MatchesInMemoryMap()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PemSource, PemDestination>().WithFallback(PemDestination.Other);
            c.CreateMap<PemEnt, PemDto>();
        });
        var mapper = cfg.CreateMapper();

        var projected = Project(cfg, AllSourceValues());

        var expected = AllSourceValues().Select(e => mapper.Map<PemEnt, PemDto>(e).Kind).ToList();
        Assert.Equal(expected, projected.Select(p => p.Kind));
    }

    [Fact]
    public void ProjectTo_RegisteredEnumMapWithOverridesIgnoreAndFallback_MatchesInMemoryMap()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PemSource, PemDestination>()
                .MapValue(PemSource.Alpha, PemDestination.Beta)
                .Ignore(PemSource.Gamma)
                .WithFallback(PemDestination.Other);
            c.CreateMap<PemEnt, PemDto>();
        });
        var mapper = cfg.CreateMapper();

        var projected = Project(cfg, AllSourceValues());

        var expected = AllSourceValues().Select(e => mapper.Map<PemEnt, PemDto>(e).Kind).ToList();
        Assert.Equal(expected, projected.Select(p => p.Kind));
        Assert.Equal(PemDestination.Beta, projected[0].Kind);
    }

    [Fact]
    public void ProjectTo_RegisteredEnumMapByNameIgnoreCase_MatchesInMemoryMap()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PemSource, PemDestination>().MapByName(ignoreCase: true).WithFallback(PemDestination.Other);
            c.CreateMap<PemEnt, PemDto>();
        });
        var mapper = cfg.CreateMapper();

        var projected = Project(cfg, AllSourceValues());

        var expected = AllSourceValues().Select(e => mapper.Map<PemEnt, PemDto>(e).Kind).ToList();
        Assert.Equal(expected, projected.Select(p => p.Kind));
    }

    [Fact]
    public void ProjectTo_EnumMapReachedThroughMapFrom_MatchesInMemoryMap()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PemSource, PemDestination>().WithFallback(PemDestination.Other);
            c.CreateMap<PemEnt, PemRenamedDto>()
                .ForMember(d => d.Category, o => o.MapFrom(s => s.Kind));
        });
        var mapper = cfg.CreateMapper();

        var projected = AllSourceValues().AsQueryable().ProjectTo<PemRenamedDto>(cfg).ToList();

        var expected = AllSourceValues().Select(e => mapper.Map<PemEnt, PemRenamedDto>(e).Category).ToList();
        Assert.Equal(expected, projected.Select(p => p.Category));
    }

    [Fact]
    public void ProjectTo_EnumMapWithUncoveredSourceValues_FailsInValidatorNamingTheValues()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PemSource, PemDestination>();
            c.CreateMap<PemEnt, PemDto>();
        });

        var ex = Assert.Throws<AtlasProjectionException>(
            () => AllSourceValues().AsQueryable().ProjectTo<PemDto>(cfg));

        var diagnostic = Assert.Single(ex.Diagnostics);
        Assert.Equal(typeof(PemSource), diagnostic.SourceType);
        Assert.Equal(typeof(PemDestination), diagnostic.DestinationType);
        Assert.Contains("Gamma", diagnostic.Reason);
        Assert.Contains("WithFallback", diagnostic.Reason);
    }

    [Fact]
    public void ProjectTo_RootEnumMap_ProjectsEnumValues()
    {
        var cfg = new MapperConfiguration(c =>
            c.CreateMap<PemSource, PemDestination>().WithFallback(PemDestination.Other));

        var projected = Enum.GetValues<PemSource>().AsQueryable().ProjectTo<PemDestination>(cfg).ToList();

        var mapper = cfg.CreateMapper();
        Assert.Equal(Enum.GetValues<PemSource>().Select(v => mapper.Map<PemSource, PemDestination>(v)), projected);
    }
}

public enum PemSource { Alpha = 1, Beta = 2, Gamma = 3 }
public enum PemDestination { Alpha = 1, Beta = 2, Other = 99 }
public class PemEnt { public PemSource Kind { get; set; } }
public class PemDto { public PemDestination Kind { get; set; } }
public class PemRenamedDto { public PemDestination Category { get; set; } }
