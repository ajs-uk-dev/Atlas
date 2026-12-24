using Atlas;

namespace Atlas.Projections.Tests;

public class ProjectionSelfContainingCollectionTests
{
    private const int OneLevel = 1;
    private const string NoMapRegistered = "(no map registered)";

    public class Node : List<Node> { }

    public class NodeDto : List<NodeDto>
    {
        public NodeDto() { }
        public NodeDto(IEnumerable<NodeDto> items) : base(items) { }
    }

    public class Holder { public Node Node { get; set; } = []; }
    public class HolderDto { public NodeDto Node { get; set; } = []; }

    public class ExtendedNodeDto : List<ExtendedNodeDto>
    {
        public ExtendedNodeDto() { }
        public ExtendedNodeDto(IEnumerable<ExtendedNodeDto> items) : base(items) { }
        public int Missing { get; set; }
    }

    public class ExtendedHolderDto { public ExtendedNodeDto Node { get; set; } = []; }

    public class Ping : List<Pong> { }
    public class Pong : List<Ping> { }

    public class PingDto : List<PongDto>
    {
        public PingDto() { }
        public PingDto(IEnumerable<PongDto> items) : base(items) { }
    }

    public class PongDto : List<PingDto>
    {
        public PongDto() { }
        public PongDto(IEnumerable<PingDto> items) : base(items) { }
    }

    public class Rally { public Ping Ping { get; set; } = []; }
    public class RallyDto { public PingDto Ping { get; set; } = []; }

    [Fact]
    public void ProjectTo_SelfContainingCollectionWithoutAMap_ReportsTheMissingMap()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<Holder, HolderDto>());

        var ex = Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<Holder>().AsQueryable().ProjectTo<HolderDto>(cfg));

        var diagnostic = Assert.Single(ex.Diagnostics);
        Assert.Equal(NoMapRegistered, diagnostic.Member);
        Assert.Equal(typeof(Node), diagnostic.SourceType);
        Assert.Equal(typeof(NodeDto), diagnostic.DestinationType);
    }

    [Fact]
    public void ProjectTo_SelfContainingCollectionWithAMap_ProjectsTheSameNumberOfTopLevelElements()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<Holder, HolderDto>();
            c.CreateMap<Node, NodeDto>();
        });
        var holder = new Holder { Node = [new Node(), new Node()] };

        var projected = new[] { holder }.AsQueryable().ProjectTo<HolderDto>(cfg).Single();

        Assert.Equal(holder.Node.Count, projected.Node.Count);
    }

    [Fact]
    public void ProjectTo_CollectionsContainingEachOtherWithoutMaps_ReportsTheMissingMap()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<Rally, RallyDto>());

        var ex = Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<Rally>().AsQueryable().ProjectTo<RallyDto>(cfg));

        Assert.Contains(ex.Diagnostics, d => d.Member == NoMapRegistered);
    }

    [Fact]
    public void ProjectTo_SelfContainingCollectionWithoutAMapAtTheDepthLimit_ReportsTheMissingMap()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<Holder, HolderDto>());

        var ex = Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<Holder>().AsQueryable().ProjectTo<HolderDto>(cfg, maxDepth: OneLevel));

        Assert.Contains(ex.Diagnostics, d => d.Member == NoMapRegistered);
    }

    [Fact]
    public void ProjectTo_SelfContainingCollectionWithAMapThatHasAnUnmappedMember_ReportsTheMember()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<Holder, ExtendedHolderDto>();
            c.CreateMap<Node, ExtendedNodeDto>();
        });

        var ex = Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<Holder>().AsQueryable().ProjectTo<ExtendedHolderDto>(cfg));

        Assert.Contains(ex.Diagnostics, d => d.Member == nameof(ExtendedNodeDto.Missing));
    }
}
