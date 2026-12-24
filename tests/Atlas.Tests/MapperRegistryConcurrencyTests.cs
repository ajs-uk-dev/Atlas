using Atlas.Internal;

namespace Atlas.Tests;

public class MapperRegistryConcurrencyTests
{
    private const int ThreadCount = 32;
    private const int RoundsPerThread = 20;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    public class Box<T> { public T? Value { get; set; } }
    public class BoxDto<T> { public T? Value { get; set; } }

    public class Tree { public int Id { get; set; } public Tree? Child { get; set; } public List<Tree> Kids { get; set; } = []; }
    public class TreeDto { public int Id { get; set; } public TreeDto? Child { get; set; } public List<TreeDto> Kids { get; set; } = []; }

    public class Left { public int Id { get; set; } public Right? Other { get; set; } }
    public class Right { public int Id { get; set; } public Left? Other { get; set; } }
    public class LeftDto { public int Id { get; set; } public RightDto? Other { get; set; } }
    public class RightDto { public int Id { get; set; } public LeftDto? Other { get; set; } }

    private static MapperConfiguration CreateConfiguration() => new(c =>
    {
        c.CreateMap(typeof(Box<>), typeof(BoxDto<>));
        c.CreateMap<Tree, TreeDto>();
        c.CreateMap<Left, LeftDto>();
        c.CreateMap<Right, RightDto>();
    });

    private static Func<IMapper, bool>[] Probes() =>
    [
        m => m.Map<Box<int>, BoxDto<int>>(new Box<int> { Value = 1 }).Value == 1,
        m => m.Map<Box<string>, BoxDto<string>>(new Box<string> { Value = "s" }).Value == "s",
        m => m.Map<Box<long>, BoxDto<long>>(new Box<long> { Value = 2 }).Value == 2,
        m => m.Map<Box<double>, BoxDto<double>>(new Box<double> { Value = 2.5 }).Value == 2.5,
        m => m.Map<Box<decimal>, BoxDto<decimal>>(new Box<decimal> { Value = 3 }).Value == 3,
        m => m.Map<Box<short>, BoxDto<short>>(new Box<short> { Value = 4 }).Value == 4,
        m => m.Map<Box<byte>, BoxDto<byte>>(new Box<byte> { Value = 5 }).Value == 5,
        m => m.Map<Box<bool>, BoxDto<bool>>(new Box<bool> { Value = true }).Value,
        m => m.Map<Box<char>, BoxDto<char>>(new Box<char> { Value = 'c' }).Value == 'c',
        m => m.Map<Box<Guid>, BoxDto<Guid>>(new Box<Guid> { Value = Guid.Empty }).Value == Guid.Empty,
        m => m.Map<Box<DateTime>, BoxDto<DateTime>>(new Box<DateTime>()).Value == default,
        m => m.Map<Box<Tree>, BoxDto<TreeDto>>(new Box<Tree> { Value = new Tree { Id = 9 } }).Value!.Id == 9,
        m => m.Map<Tree, TreeDto>(NewTree()).Child!.Child!.Id == 3,
        m => m.Map<List<Tree>, List<TreeDto>>([NewTree()])[0].Kids[0].Id == 4,
        m => m.Map<Left, LeftDto>(new Left { Other = new Right { Other = new Left { Id = 5 } } }).Other!.Other!.Id == 5,
        m => m.Map<Tree[], HashSet<TreeDto>>([NewTree()]).Count == 1,
        m => m.Map<string>("text") == "text",
    ];

    private static Tree NewTree() => new()
    {
        Id = 1,
        Child = new Tree { Id = 2, Child = new Tree { Id = 3 } },
        Kids = [new Tree { Id = 4 }],
    };

    [Fact]
    public void ManyThreads_FirstUseOfManyPairs_CompileEachPairOnceAndMapCorrectly()
    {
        var configuration = CreateConfiguration();
        var mapper = configuration.CreateMapper();
        var probes = Probes();

        RunConcurrently(thread =>
        {
            for (var round = 0; round < RoundsPerThread; round++)
                for (var i = 0; i < probes.Length; i++)
                    Assert.True(probes[(i + thread) % probes.Length](mapper));
        });

        foreach (var typeMap in configuration.Internal_Registry.AllTypeMaps)
            Assert.InRange(configuration.Internal_CompileCountFor(typeMap.Pair), 0, 1);
    }

    [Fact]
    public void ManyThreads_RecursiveAndMutuallyRecursivePairs_CompileWithoutDeadlock()
    {
        var configuration = CreateConfiguration();
        var mapper = configuration.CreateMapper();

        RunConcurrently(_ =>
        {
            Assert.Equal(3, mapper.Map<Tree, TreeDto>(NewTree()).Child!.Child!.Id);
            Assert.Equal(6, mapper.Map<Right, RightDto>(new Right { Other = new Left { Other = new Right { Id = 6 } } }).Other!.Other!.Id);
        });

        Assert.Equal(1, configuration.Internal_CompileCountFor(new TypePair(typeof(Tree), typeof(TreeDto))));
        Assert.Equal(1, configuration.Internal_CompileCountFor(new TypePair(typeof(Left), typeof(LeftDto))));
    }

    [Fact]
    public void ManyThreads_CompileMappingsAndMapTogether_CompileEachPairOnce()
    {
        var configuration = CreateConfiguration();
        var mapper = configuration.CreateMapper();

        RunConcurrently(thread =>
        {
            if (thread % 2 == 0) configuration.CompileMappings();
            else Assert.Equal(3, mapper.Map<Tree, TreeDto>(NewTree()).Child!.Child!.Id);
        });

        Assert.Equal(1, configuration.Internal_CompileCountFor(new TypePair(typeof(Tree), typeof(TreeDto))));
    }

    private static void RunConcurrently(Action<int> body)
    {
        using var start = new Barrier(ThreadCount);
        var failures = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        var threads = Enumerable.Range(0, ThreadCount).Select(index => new Thread(() =>
        {
            try
            {
                start.SignalAndWait();
                body(index);
            }
            catch (Exception ex)
            {
                failures.Enqueue(ex);
            }
        }) { IsBackground = true }).ToList();

        threads.ForEach(t => t.Start());
        var finished = threads.All(t => t.Join(Timeout));

        Assert.True(finished, "Mapping threads did not finish: deadlock or livelock in the registry.");
        Assert.Empty(failures);
    }
}
