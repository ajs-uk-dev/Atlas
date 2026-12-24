using Atlas;

namespace Atlas.Projections.Tests;

public class ProjectionRevisitedPairValidationTests
{
    private const int FourLevels = 4;
    private const string NoMapRegistered = "(no map registered)";

    public class Detail { public int Id { get; set; } }
    public class DetailDto { public int Id { get; set; } public int Missing { get; set; } }
    public class Leaf { public Detail Detail { get; set; } = new(); }
    public class LeafDto { public DetailDto Detail { get; set; } = new(); }
    public class Wrapper { public Leaf Leaf { get; set; } = new(); }
    public class WrapperDto { public LeafDto Leaf { get; set; } = new(); }

    public class DeepFirst { public Wrapper Wrapper { get; set; } = new(); public Leaf Leaf { get; set; } = new(); }
    public class DeepFirstDto { public WrapperDto Wrapper { get; set; } = new(); public LeafDto Leaf { get; set; } = new(); }
    public class ShallowFirst { public Leaf Leaf { get; set; } = new(); public Wrapper Wrapper { get; set; } = new(); }
    public class ShallowFirstDto { public LeafDto Leaf { get; set; } = new(); public WrapperDto Wrapper { get; set; } = new(); }

    private static MapperConfiguration Configure<TRoot, TRootDto>(bool mapDetail = true) => new(c =>
    {
        c.CreateMap<TRoot, TRootDto>();
        c.CreateMap<Wrapper, WrapperDto>();
        c.CreateMap<Leaf, LeafDto>();
        if (mapDetail) c.CreateMap<Detail, DetailDto>();
    });

    private static AtlasProjectionException ProjectionFailure<TRoot, TRootDto>(MapperConfiguration cfg) =>
        Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<TRoot>().AsQueryable().ProjectTo<TRootDto>(cfg));

    [Fact]
    public void ProjectTo_PairFirstMetDeeper_IsValidatedAgainAtTheShallowerDepth()
    {
        var ex = ProjectionFailure<DeepFirst, DeepFirstDto>(Configure<DeepFirst, DeepFirstDto>());

        Assert.Contains(ex.Diagnostics, d => d.Member == nameof(DetailDto.Missing));
    }

    [Fact]
    public void ProjectTo_PairFirstMetShallower_IsValidated()
    {
        var ex = ProjectionFailure<ShallowFirst, ShallowFirstDto>(Configure<ShallowFirst, ShallowFirstDto>());

        Assert.Contains(ex.Diagnostics, d => d.Member == nameof(DetailDto.Missing));
    }

    [Fact]
    public void ProjectTo_MissingMapBelowAPairFirstMetDeeper_IsReported()
    {
        var cfg = Configure<DeepFirst, DeepFirstDto>(mapDetail: false);

        var ex = ProjectionFailure<DeepFirst, DeepFirstDto>(cfg);

        Assert.Contains(ex.Diagnostics, d => d.Member == NoMapRegistered);
    }

    [Fact]
    public void ProjectTo_DiagnosticReachedByTwoPaths_IsReportedOnce()
    {
        var cfg = Configure<DeepFirst, DeepFirstDto>();

        var ex = Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<DeepFirst>().AsQueryable().ProjectTo<DeepFirstDto>(cfg, maxDepth: FourLevels));

        Assert.Single(ex.Diagnostics);
    }
}
