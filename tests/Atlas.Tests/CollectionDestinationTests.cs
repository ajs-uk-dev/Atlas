using System.Collections.Immutable;
using System.Collections.ObjectModel;
using Atlas.Internal;

namespace Atlas.Tests;

public class CollectionDestinationTests
{
    public class Item { public int Id { get; set; } }
    public class ItemDto { public int Id { get; set; } }

    public class IntsSrc { public List<int>? Values { get; set; } = [1, 2, 2, 3]; }
    public class HashSetDst { public HashSet<int> Values { get; set; } = []; }
    public class SetInterfaceDst { public ISet<int> Values { get; set; } = new HashSet<int>(); }
    public class ReadOnlySetDst { public IReadOnlySet<int>? Values { get; set; } }
    public class SortedSetDst { public SortedSet<int>? Values { get; set; } }
    public class QueueDst { public Queue<int>? Values { get; set; } }
    public class LinkedDst { public LinkedList<int>? Values { get; set; } }
    public class ObservableDst { public ObservableCollection<int>? Values { get; set; } }
    public class ListInterfaceDst { public IList<int>? Values { get; set; } }
    public class EnumerableDst { public IEnumerable<int>? Values { get; set; } }
    public class ImmutableDst { public ImmutableList<int>? Values { get; set; } }
    public class MatrixDst { public int[,]? Values { get; set; } }

    public class ItemsSrc { public List<Item>? Items { get; set; } = [new Item { Id = 1 }, new Item { Id = 2 }]; }
    public class ItemDtoSetDst { public HashSet<ItemDto>? Items { get; set; } }

    public class ObjectCtorList : List<int> { public ObjectCtorList(object tag) { Tag = tag; } public object Tag { get; } }
    public class BothCtorsList : List<int>
    {
        public BothCtorsList(object tag) { Tag = tag; }
        public BothCtorsList(IEnumerable<int> items) : base(items) { }
        public object? Tag { get; }
    }
    public class ObjectCtorDst { public ObjectCtorList? Values { get; set; } }
    public class BothCtorsDst { public BothCtorsList? Values { get; set; } }

    private static IMapper Create(Action<MapperConfigurationExpression> configure) =>
        new MapperConfiguration(configure).CreateMapper();

    [Fact]
    public void Member_ListToHashSet_Maps()
    {
        var mapper = Create(c => c.CreateMap<IntsSrc, HashSetDst>());

        var dst = mapper.Map<IntsSrc, HashSetDst>(new IntsSrc());

        Assert.Equal([1, 2, 3], dst.Values.OrderBy(v => v));
    }

    [Fact]
    public void Member_ListToSetInterfaces_BuildsHashSet()
    {
        var setMapper = Create(c => c.CreateMap<IntsSrc, SetInterfaceDst>());
        var readOnlyMapper = Create(c => c.CreateMap<IntsSrc, ReadOnlySetDst>());

        Assert.IsType<HashSet<int>>(setMapper.Map<IntsSrc, SetInterfaceDst>(new IntsSrc()).Values);
        Assert.IsType<HashSet<int>>(readOnlyMapper.Map<IntsSrc, ReadOnlySetDst>(new IntsSrc()).Values);
    }

    [Fact]
    public void Member_ConcreteCollectionsWithEnumerableConstructor_Map()
    {
        Assert.Equal([1, 2, 3], Create(c => c.CreateMap<IntsSrc, SortedSetDst>()).Map<IntsSrc, SortedSetDst>(new IntsSrc()).Values);
        Assert.Equal([1, 2, 2, 3], Create(c => c.CreateMap<IntsSrc, QueueDst>()).Map<IntsSrc, QueueDst>(new IntsSrc()).Values);
        Assert.Equal([1, 2, 2, 3], Create(c => c.CreateMap<IntsSrc, LinkedDst>()).Map<IntsSrc, LinkedDst>(new IntsSrc()).Values);
        Assert.Equal([1, 2, 2, 3], Create(c => c.CreateMap<IntsSrc, ObservableDst>()).Map<IntsSrc, ObservableDst>(new IntsSrc()).Values);
    }

    [Fact]
    public void Member_ListInterfaces_StillGetAList()
    {
        Assert.IsType<List<int>>(Create(c => c.CreateMap<IntsSrc, ListInterfaceDst>()).Map<IntsSrc, ListInterfaceDst>(new IntsSrc()).Values);
        Assert.IsType<List<int>>(Create(c => c.CreateMap<IntsSrc, EnumerableDst>()).Map<IntsSrc, EnumerableDst>(new IntsSrc()).Values);
    }

    [Fact]
    public void Member_NullSourceCollection_GivesEmptySet()
    {
        var mapper = Create(c => c.CreateMap<IntsSrc, HashSetDst>());

        Assert.Empty(mapper.Map<IntsSrc, HashSetDst>(new IntsSrc { Values = null }).Values);
    }

    [Fact]
    public void Member_ElementsAreMappedBeforeTheSetIsBuilt()
    {
        var mapper = Create(c =>
        {
            c.CreateMap<Item, ItemDto>();
            c.CreateMap<ItemsSrc, ItemDtoSetDst>();
        });

        var dst = mapper.Map<ItemsSrc, ItemDtoSetDst>(new ItemsSrc());

        Assert.Equal([1, 2], dst.Items!.Select(i => i.Id).OrderBy(i => i));
    }

    [Fact]
    public void Member_UnsupportedDestination_ThrowsAtlasMappingExceptionNamingTheType()
    {
        var mapper = Create(c => c.CreateMap<IntsSrc, ImmutableDst>());

        var ex = Assert.Throws<AtlasMappingException>(() => mapper.Map<IntsSrc, ImmutableDst>(new IntsSrc()));

        Assert.Contains("ImmutableList", ex.Message);
    }

    [Fact]
    public void Member_MultiDimensionalArrayDestination_ThrowsAtlasMappingException()
    {
        var mapper = Create(c => c.CreateMap<IntsSrc, MatrixDst>());

        Assert.Throws<AtlasMappingException>(() => mapper.Map<IntsSrc, MatrixDst>(new IntsSrc()));
    }

    [Fact]
    public void TopLevel_ListToHashSet_Maps()
    {
        var mapper = Create(_ => { });

        var set = mapper.Map<List<int>, HashSet<int>>([1, 2, 2]);

        Assert.Equal([1, 2], set.OrderBy(v => v));
    }

    [Fact]
    public void TopLevel_ArrayToHashSetWithElementMap_Maps()
    {
        var mapper = Create(c => c.CreateMap<Item, ItemDto>());

        var set = mapper.Map<Item[], HashSet<ItemDto>>([new Item { Id = 5 }]);

        Assert.Equal(5, Assert.Single(set).Id);
    }

    [Fact]
    public void TopLevel_UnsupportedDestination_ThrowsAtlasMappingException()
    {
        var mapper = Create(_ => { });

        Assert.Throws<AtlasMappingException>(() => mapper.Map<List<int>, ImmutableList<int>>([1]));
    }

    [Fact]
    public void RegisteredCollectionMap_ToHashSet_Maps()
    {
        var mapper = Create(c =>
        {
            c.CreateMap<Item, ItemDto>();
            c.CreateMap<List<Item>, HashSet<ItemDto>>();
        });

        var set = mapper.Map<List<Item>, HashSet<ItemDto>>([new Item { Id = 9 }]);

        Assert.Equal(9, Assert.Single(set).Id);
    }

    [Fact]
    public void ConstructorTakingOnlyAnAssignableParameter_IsNotUsed()
    {
        Assert.False(CollectionDestinations.CanBuild(typeof(ObjectCtorList)));
        var mapper = Create(c => c.CreateMap<IntsSrc, ObjectCtorDst>());

        Assert.Throws<AtlasMappingException>(() => mapper.Map<IntsSrc, ObjectCtorDst>(new IntsSrc()));
    }

    [Fact]
    public void ExactEnumerableConstructor_IsPreferredOverAnAssignableOne()
    {
        var mapper = Create(c => c.CreateMap<IntsSrc, BothCtorsDst>());

        var dst = mapper.Map<IntsSrc, BothCtorsDst>(new IntsSrc());

        Assert.Equal([1, 2, 2, 3], dst.Values);
        Assert.Null(dst.Values!.Tag);
    }

    [Theory]
    [InlineData(typeof(int[]), true)]
    [InlineData(typeof(List<int>), true)]
    [InlineData(typeof(IList<int>), true)]
    [InlineData(typeof(IEnumerable<int>), true)]
    [InlineData(typeof(IReadOnlyList<int>), true)]
    [InlineData(typeof(HashSet<int>), true)]
    [InlineData(typeof(ISet<int>), true)]
    [InlineData(typeof(IReadOnlySet<int>), true)]
    [InlineData(typeof(SortedSet<int>), true)]
    [InlineData(typeof(Queue<int>), true)]
    [InlineData(typeof(ImmutableList<int>), false)]
    [InlineData(typeof(int[,]), false)]
    [InlineData(typeof(string), false)]
    [InlineData(typeof(int), false)]
    [InlineData(typeof(System.Collections.ArrayList), false)]
    public void CanBuild_ReportsSupportedDestinationTypes(Type destination, bool expected) =>
        Assert.Equal(expected, CollectionDestinations.CanBuild(destination));
}
