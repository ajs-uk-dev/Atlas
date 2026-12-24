using Atlas.Internal;

namespace Atlas.Tests;

public class MapperCyclicGraphTests
{
    private const int StackBytes = 16 * 1024 * 1024;
    private const int RunawayLimit = 500;

    public class Node { public string Name { get; set; } = ""; public Node? Next { get; set; } }
    public class NodeDto { public string Name { get; set; } = ""; public NodeDto? Next { get; set; } }
    public class Holder { public Node? Head { get; set; } }
    public class HolderDto { public NodeDto? Head { get; set; } }
    public class Plain { public int Id { get; set; } }
    public class PlainDto { public int Id { get; set; } }

    public class Shape { public string Name { get; set; } = ""; }
    public class ShapeDto { public string Name { get; set; } = ""; }
    public class Ring : Shape { public Ring? Inner { get; set; } }
    public class RingDto : ShapeDto { public RingDto? Inner { get; set; } }

    private static int _nodeMaps;

    private static MapperConfiguration CreateConfiguration() => new(c =>
    {
        c.CreateMap<Node, NodeDto>().PreserveReferences().BeforeMap((_, _) => CountNodeMap());
        c.CreateMap<Holder, HolderDto>();
        c.CreateMap<Dictionary<string, Node>, Dictionary<string, NodeDto>>();
        c.CreateMap<Plain, PlainDto>();
        c.CreateMap<Shape, ShapeDto>().Include<Ring, RingDto>();
        c.CreateMap<Ring, RingDto>().PreserveReferences();
    });

    private static void CountNodeMap()
    {
        if (++_nodeMaps > RunawayLimit)
            throw new InvalidOperationException("Runaway recursion: the cyclic graph was not cut by reference preservation.");
    }

    private static (Node A, Node B) Cycle()
    {
        var a = new Node { Name = "a" };
        var b = new Node { Name = "b", Next = a };
        a.Next = b;
        return (a, b);
    }

    private static T OnBoundedStack<T>(Func<T> work)
    {
        T result = default!;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { result = work(); }
            catch (Exception ex) { failure = ex; }
        }, StackBytes);
        thread.Start();
        thread.Join();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        return result;
    }

    [Fact]
    public void TopLevelList_OfFlaggedElements_CutsTheCycle()
    {
        var mapper = CreateConfiguration().CreateMapper();
        var (a, b) = Cycle();

        _nodeMaps = 0;
        var list = OnBoundedStack(() => mapper.Map<List<Node>, List<NodeDto>>([a, b]));

        Assert.Equal(2, list.Count);
        Assert.Same(list[0], list[0].Next!.Next);
        Assert.Same(list[1], list[0].Next);
        Assert.Equal(2, _nodeMaps);
    }

    [Fact]
    public void TopLevelArray_ToSet_CutsTheCycle()
    {
        var mapper = CreateConfiguration().CreateMapper();
        var (a, _) = Cycle();

        _nodeMaps = 0;
        var set = OnBoundedStack(() => mapper.Map<Node[], HashSet<NodeDto>>([a]));

        Assert.Single(set);
        Assert.Equal(2, _nodeMaps);
    }

    [Fact]
    public void TopLevelDictionary_OfFlaggedValues_CutsTheCycle()
    {
        var mapper = CreateConfiguration().CreateMapper();
        var (a, _) = Cycle();

        _nodeMaps = 0;
        var map = OnBoundedStack(() => mapper.Map<Dictionary<string, Node>, Dictionary<string, NodeDto>>(new() { ["a"] = a }));

        Assert.Same(map["a"], map["a"].Next!.Next);
        Assert.Equal(2, _nodeMaps);
    }

    [Fact]
    public void UnflaggedBase_WithFlaggedIncludedDerived_CutsTheCycle()
    {
        var mapper = CreateConfiguration().CreateMapper();
        var ring = new Ring { Name = "r" };
        ring.Inner = ring;

        var dto = OnBoundedStack(() => (RingDto)mapper.Map<Shape, ShapeDto>(ring));

        Assert.Same(dto, dto.Inner);
    }

    [Fact]
    public void NeedsContext_IsTrueOnlyWhenAFlaggedMapIsReachable()
    {
        var registry = CreateConfiguration().Internal_Registry;

        Assert.True(registry.NeedsContext(new TypePair(typeof(Node), typeof(NodeDto))));
        Assert.True(registry.NeedsContext(new TypePair(typeof(List<Node>), typeof(List<NodeDto>))));
        Assert.True(registry.NeedsContext(new TypePair(typeof(Node[]), typeof(HashSet<NodeDto>))));
        Assert.True(registry.NeedsContext(new TypePair(typeof(Dictionary<string, Node>), typeof(Dictionary<string, NodeDto>))));
        Assert.True(registry.NeedsContext(new TypePair(typeof(Shape), typeof(ShapeDto))));
        Assert.True(registry.NeedsContext(new TypePair(typeof(List<List<Node>>), typeof(List<List<NodeDto>>))));
    }

    [Fact]
    public void NeedsContext_IsFalseForPairsThatReachNoFlaggedMap()
    {
        var registry = CreateConfiguration().Internal_Registry;

        Assert.False(registry.NeedsContext(new TypePair(typeof(Plain), typeof(PlainDto))));
        Assert.False(registry.NeedsContext(new TypePair(typeof(Holder), typeof(HolderDto))));
        Assert.False(registry.NeedsContext(new TypePair(typeof(List<Plain>), typeof(List<PlainDto>))));
        Assert.False(registry.NeedsContext(new TypePair(typeof(List<string>), typeof(string[]))));
        Assert.False(registry.NeedsContext(new TypePair(typeof(int), typeof(long))));
    }
}
