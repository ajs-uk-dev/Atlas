namespace Atlas.Tests;

public class MapperTopLevelCollectionTests
{
    public class Item { public int Id { get; set; } }
    public class ItemDto { public int Id { get; set; } }
    public class Unmapped { }
    public class UnmappedDto { }
    public class NoCtor { private NoCtor() { } }
    public class WithNoCtorList { public List<Item>? Items { get; set; } }
    public class WithNoCtorListDto { public List<NoCtor>? Items { get; set; } }
    public class DictSrc { public Dictionary<string, int>? Map { get; set; } }
    public class DictDst { public Dictionary<string, int>? Map { get; set; } }

    private static IMapper Create(Action<MapperConfigurationExpression> configure) =>
        new MapperConfiguration(configure).CreateMapper();

    [Fact]
    public void ListToList_WithElementMap_MapsEachElement()
    {
        var mapper = Create(c => c.CreateMap<Item, ItemDto>());

        var dtos = mapper.Map<List<Item>, List<ItemDto>>([new Item { Id = 1 }, new Item { Id = 2 }]);

        Assert.Equal([1, 2], dtos.Select(d => d.Id));
    }

    [Fact]
    public void ListToList_NullElementsStayNull()
    {
        var mapper = Create(c => c.CreateMap<Item, ItemDto>());

        var dtos = mapper.Map<List<Item?>, List<ItemDto?>>([new Item { Id = 1 }, null]);

        Assert.Equal(2, dtos.Count);
        Assert.Null(dtos[1]);
    }

    [Fact]
    public void SameElementType_ListToList_CopiesIntoANewList()
    {
        var mapper = Create(_ => { });
        var source = new List<string> { "a", "b" };

        var copy = mapper.Map<List<string>, List<string>>(source);

        Assert.Equal(source, copy);
        Assert.NotSame(source, copy);
    }

    [Fact]
    public void SameElementType_ListToArray_CopiesIntoANewArray()
    {
        var mapper = Create(_ => { });

        var array = mapper.Map<List<string>, string[]>(["a", null!, "c"]);

        Assert.Equal(["a", null, "c"], array);
    }

    [Fact]
    public void SameElementType_LazyEnumerable_IsEnumeratedOnce()
    {
        var mapper = Create(_ => { });
        var enumerations = 0;
        IEnumerable<int> Numbers()
        {
            enumerations++;
            yield return 1;
            yield return 2;
        }

        var list = mapper.Map<IEnumerable<int>, List<int>>(Numbers());
        var array = mapper.Map<IEnumerable<int>, int[]>(Numbers());

        Assert.Equal([1, 2], list);
        Assert.Equal([1, 2], array);
        Assert.Equal(2, enumerations);
    }

    [Fact]
    public void SameElementType_NullableValueElements_KeepNulls()
    {
        var mapper = Create(_ => { });

        Assert.Equal([1, null], mapper.Map<List<int?>, int?[]>([1, null]));
    }

    [Fact]
    public void ArrayToList_AndListToArray_WithElementMap()
    {
        var mapper = Create(c => c.CreateMap<Item, ItemDto>());

        Assert.Equal([7], mapper.Map<Item[], List<ItemDto>>([new Item { Id = 7 }]).Select(d => d.Id));
        Assert.Equal([8], mapper.Map<List<Item>, ItemDto[]>([new Item { Id = 8 }]).Select(d => d.Id));
    }

    [Fact]
    public void NestedCollections_AreCopiedAtEveryLevel()
    {
        var mapper = Create(_ => { });
        var inner = new List<int> { 1 };

        var copy = mapper.Map<List<List<int>>, List<List<int>>>([inner]);

        Assert.Equal([1], copy[0]);
        Assert.NotSame(inner, copy[0]);
    }

    [Fact]
    public void NullSource_GivesNull()
    {
        var mapper = Create(_ => { });

        Assert.Null(mapper.Map<List<int>, List<int>>(null!));
    }

    [Fact]
    public void ElementWithoutMap_ThrowsInvalidOperationExceptionWithTheOriginalMessage()
    {
        var mapper = Create(_ => { });

        var ex = Assert.Throws<InvalidOperationException>(() =>
            mapper.Map<List<Unmapped>, List<UnmappedDto>>([new Unmapped()]));

        Assert.Equal("No map registered for Unmapped -> UnmappedDto.", ex.Message);
    }

    [Fact]
    public void ElementWithoutMap_EmptyOrNullOnlyCollections_StillSucceed()
    {
        var mapper = Create(_ => { });

        Assert.Empty(mapper.Map<List<Unmapped>, List<UnmappedDto>>([]));
        Assert.Equal(2, mapper.Map<List<Unmapped?>, List<UnmappedDto?>>([null, null]).Count);
    }

    [Fact]
    public void RepeatedCalls_ReturnIndependentResults()
    {
        var mapper = Create(c => c.CreateMap<Item, ItemDto>());
        var source = new List<Item> { new() { Id = 3 } };

        var first = mapper.Map<List<Item>, List<ItemDto>>(source);
        var second = mapper.Map<List<Item>, List<ItemDto>>(source);

        Assert.NotSame(first, second);
        Assert.Equal(3, second[0].Id);
    }

    [Fact]
    public void DictionaryMember_SameTypeKeysAndValues_AreCopied()
    {
        var mapper = Create(c => c.CreateMap<DictSrc, DictDst>());

        var dst = mapper.Map<DictSrc, DictDst>(new DictSrc { Map = new Dictionary<string, int> { ["a"] = 1 } });

        Assert.Equal(1, dst.Map!["a"]);
    }

    [Fact]
    public void ElementPlanThatCannotBeBuilt_EmptyAndNullOnlyCollections_StillSucceed()
    {
        var mapper = Create(c =>
        {
            c.CreateMap<Item, NoCtor>();
            c.CreateMap<WithNoCtorList, WithNoCtorListDto>();
        });

        Assert.Empty(mapper.Map<List<Item>, List<NoCtor>>([]));
        Assert.Single(mapper.Map<List<Item?>, List<NoCtor?>>([null]));
        Assert.Empty(mapper.Map<WithNoCtorList, WithNoCtorListDto>(new WithNoCtorList { Items = [] }).Items!);
    }

    [Fact]
    public void ElementPlanThatCannotBeBuilt_FailsOnTheFirstNonNullElement()
    {
        var mapper = Create(c => c.CreateMap<Item, NoCtor>());

        Assert.Throws<InvalidOperationException>(() => mapper.Map<List<Item>, List<NoCtor>>([new Item()]));
    }

    [Fact]
    public void UnsupportedCollectionElementDestination_EmptyOuterCollection_StillSucceeds()
    {
        var mapper = Create(_ => { });

        Assert.Empty(mapper.Map<List<SortedDictionary<string, int>>, List<SortedDictionary<string, int>>>([]));
        Assert.Empty(mapper.Map<List<SortedDictionary<string, int>>, SortedDictionary<string, int>[]>([]));
    }

    [Fact]
    public void ElementMap_IsResolvedOncePerCallAndOnlyForNonNullElements()
    {
        var mapper = Create(c => c.CreateMap<Item, ItemDto>());
        var config = mapper.ConfigurationProvider;
        var pair = new Atlas.Internal.TypePair(typeof(Item), typeof(ItemDto));

        mapper.Map<List<Item?>, List<ItemDto?>>([null, null]);
        Assert.False(config.Internal_HasDelegate(pair));

        mapper.Map<List<Item?>, List<ItemDto?>>([null, new Item()]);
        Assert.Equal(1, config.Internal_CompileCountFor(pair));
    }
}
