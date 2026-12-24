using System.Collections.ObjectModel;

namespace Atlas.Tests;

public class ConfigurationValidatorCollectionTests
{
    public class Item { public string Name { get; set; } = ""; }
    public class ItemDto { public string Name { get; set; } = ""; }

    public class Holder<T> { public T Items { get; set; } = default!; }

    [Fact]
    public void CollectionMember_DestinationTypeCannotBeBuilt_IsReported()
    {
        var config = new MapperConfiguration(c =>
        {
            c.CreateMap<Item, ItemDto>();
            c.CreateMap<Holder<List<Item>>, Holder<ReadOnlyCollection<ItemDto>>>();
        });

        var ex = Assert.Throws<AtlasConfigurationException>(() => config.AssertConfigurationIsValid());

        var error = Assert.Single(ex.Errors);
        Assert.Equal(nameof(Holder<int>.Items), error.DestinationMemberName);
        Assert.Contains("not a supported collection type", error.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void CollectionMember_DestinationTypeCannotBeBuilt_ReallyFailsAtMapTime()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<Item, ItemDto>();
            c.CreateMap<Holder<List<Item>>, Holder<ReadOnlyCollection<ItemDto>>>();
        }).CreateMapper();

        Assert.Throws<AtlasMappingException>(() =>
            mapper.Map<Holder<ReadOnlyCollection<ItemDto>>>(new Holder<List<Item>> { Items = [new Item()] }));
    }

    [Fact]
    public void CollectionMember_ElementMapNotRegistered_IsReported()
    {
        var config = new MapperConfiguration(c => c.CreateMap<Holder<List<Item>>, Holder<List<ItemDto>>>());

        var ex = Assert.Throws<AtlasConfigurationException>(() => config.AssertConfigurationIsValid());

        var error = Assert.Single(ex.Errors);
        Assert.Equal(nameof(Holder<int>.Items), error.DestinationMemberName);
        Assert.Contains(nameof(Item), error.Reason, StringComparison.Ordinal);
        Assert.Contains(nameof(ItemDto), error.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void CollectionMember_ElementMapNotRegistered_ReallyFailsAtMapTime()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<Holder<List<Item>>, Holder<List<ItemDto>>>()).CreateMapper();

        Assert.Throws<InvalidOperationException>(() =>
            mapper.Map<Holder<List<ItemDto>>>(new Holder<List<Item>> { Items = [new Item()] }));
    }

    [Fact]
    public void CollectionMember_ElementsNeedAConversionTheMapperDoesNotApply_IsReported()
    {
        var config = new MapperConfiguration(c => c.CreateMap<Holder<List<int>>, Holder<List<long>>>());

        var ex = Assert.Throws<AtlasConfigurationException>(() => config.AssertConfigurationIsValid());

        Assert.Equal(nameof(Holder<int>.Items), Assert.Single(ex.Errors).DestinationMemberName);
    }

    [Fact]
    public void CollectionMember_NestedCollectionElementMapNotRegistered_IsReported()
    {
        var config = new MapperConfiguration(c => c.CreateMap<Holder<List<List<Item>>>, Holder<List<ItemDto[]>>>());

        var ex = Assert.Throws<AtlasConfigurationException>(() => config.AssertConfigurationIsValid());

        Assert.Contains(nameof(ItemDto), Assert.Single(ex.Errors).Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void CollectionMember_SetDestinationWithRegisteredElementMap_IsValid()
    {
        var config = new MapperConfiguration(c =>
        {
            c.CreateMap<Item, ItemDto>();
            c.CreateMap<Holder<List<Item>>, Holder<HashSet<ItemDto>>>();
        });

        config.AssertConfigurationIsValid();
    }

    [Fact]
    public void CollectionMember_ArrayAndNestedDestinationsWithRegisteredElementMap_AreValid()
    {
        var config = new MapperConfiguration(c =>
        {
            c.CreateMap<Item, ItemDto>();
            c.CreateMap<Holder<List<Item>>, Holder<ItemDto[]>>();
            c.CreateMap<Holder<List<List<Item>>>, Holder<List<ItemDto[]>>>();
        });

        config.AssertConfigurationIsValid();
    }

    [Fact]
    public void CollectionMember_SameElementTypeInADifferentCollection_IsValid()
    {
        var config = new MapperConfiguration(c =>
        {
            c.CreateMap<Holder<int[]>, Holder<List<int>>>();
            c.CreateMap<Holder<List<string>>, Holder<ISet<string>>>();
        });

        config.AssertConfigurationIsValid();
    }
}
